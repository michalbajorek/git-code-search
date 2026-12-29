using GitCodeSearch.Model;
using GitCodeSearch.Utilities;
using System;
using System.Buffers;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Git.Implementations;

/// <summary>
/// Runs git in a repository. Both output streams are always read while git runs:
/// a stream nobody reads fills its pipe buffer (a few kB) and git then waits forever.
/// A cancelled or abandoned git is killed and nothing waits for it: a process started by git
/// can keep its output open long after git itself was killed.
/// </summary>
internal sealed class GitProcess : IGitProcess
{
    /// <summary>
    /// Whether <paramref name="exception"/> is a failure of running git: git cannot be started, e.g. it is not installed
    /// or the folder of the repository is gone (<see cref="Win32Exception"/>), the process was already disposed
    /// (<see cref="InvalidOperationException"/>), or its output could not be read (<see cref="IOException"/>).
    /// </summary>
    public static bool IsGitFailure(Exception exception) =>
        exception is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException;

    /// <summary>
    /// Returns the output lines of git, decoded as UTF-8: what git itself writes, e.g. paths, branches and commit messages.
    /// Its error output is not a line: when git fails, it goes to <paramref name="onError"/>.
    /// </summary>
    public async IAsyncEnumerable<string> StreamLinesAsync(Repository repository, IEnumerable<string> arguments,
        Action<string>? onError = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var line in StreamByteLinesAsync(repository, arguments, onError, cancellationToken)
            .ConfigureAwait(false))
            yield return Encoding.UTF8.GetString(line);
    }

    /// <summary>
    /// Returns the output lines of git as bytes, without the line end ("\n" or "\r\n"). For output which holds the text of files,
    /// which git gives in the encoding of the file, e.g. the lines git grep found; see <see cref="TextDecoding"/>.
    /// Its error output is not a line: when git fails, it goes to <paramref name="onError"/>.
    /// </summary>
    public async IAsyncEnumerable<byte[]> StreamByteLinesAsync(Repository repository, IEnumerable<string> arguments,
        Action<string>? onError = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var git = RunningGit.Start(repository, arguments);

        var process = git.Process;
        var errorTask = process.StandardError.ReadToEndAsync(CancellationToken.None);

        try
        {
            using var registration = git.KillOnCancel(cancellationToken);
            var output = process.StandardOutput.BaseStream;
            var buffer = new byte[64 * 1024];
            var line = new ArrayBufferWriter<byte>();
            int read;

            while ((read = await output.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                int start = 0;
                int end;

                while ((end = Array.IndexOf(buffer, (byte)'\n', start, read - start)) >= 0)
                {
                    var bytes = buffer.AsSpan(start, end - start);
                    start = end + 1;

                    if (cancellationToken.IsCancellationRequested)
                        yield break;

                    // a line within the buffer is copied once; only one begun in the read before goes through the writer
                    if (line.WrittenCount == 0)
                    {
                        yield return ToLine(bytes);
                    }
                    else
                    {
                        line.Write(bytes);
                        yield return ToLine(line.WrittenSpan);
                        line.ResetWrittenCount();
                    }
                }

                line.Write(buffer.AsSpan(start, read - start));
            }

            // the last line may have no line end
            if (line.WrittenCount > 0 && !cancellationToken.IsCancellationRequested)
                yield return ToLine(line.WrittenSpan);

            await process.WaitForExitAsync(cancellationToken)
                .ConfigureAwait(false);
            string error = await errorTask.WaitAsync(cancellationToken)
                .ConfigureAwait(false);

            // as in RunCoreAsync: the output of a killed git ends like the one of a finished git
            cancellationToken.ThrowIfCancellationRequested();

            if (process.ExitCode != 0 && !string.IsNullOrWhiteSpace(error))
                onError?.Invoke(error);
        }
        finally
        {
            // also when the caller stops before the end of the output
            git.Release(errorTask);
        }
    }

    private static byte[] ToLine(ReadOnlySpan<byte> bytes) =>
        (bytes.Length > 0 && bytes[^1] == '\r' ? bytes[..^1] : bytes).ToArray();

    public async Task<string> GetOutputAsync(Repository repository, IEnumerable<string> arguments, CancellationToken cancellationToken = default)
    {
        var bytes = await GetOutputBytesAsync(repository, arguments, cancellationToken).ConfigureAwait(false);
        return Encoding.UTF8.GetString(bytes);
    }

    public async Task<byte[]> GetOutputBytesAsync(Repository repository, IEnumerable<string> arguments, CancellationToken cancellationToken = default)
    {
        return (await RunCoreAsync(repository, arguments, null, cancellationToken).ConfigureAwait(false)).Output;
    }

    /// <summary>
    /// Runs git and returns its output and its error output.
    /// </summary>
    /// <param name="environment">Variables set for git and the processes it starts, in addition to those of the application.</param>
    public async Task<GitResult> ExecuteAsync(Repository repository, IEnumerable<string> arguments,
        IReadOnlyDictionary<string, string>? environment = null, CancellationToken cancellationToken = default)
    {
        var (exitCode, output, error) = await RunCoreAsync(repository, arguments, environment, cancellationToken)
            .ConfigureAwait(false);
        return new GitResult(exitCode, Encoding.UTF8.GetString(output), error);
    }

    /// <summary>
    /// Runs git and returns its output as bytes and its error output.
    /// </summary>
    private static async Task<(int ExitCode, byte[] Output, string Error)> RunCoreAsync(Repository repository, IEnumerable<string> arguments,
        IReadOnlyDictionary<string, string>? environment, CancellationToken cancellationToken)
    {
        var git = RunningGit.Start(repository, arguments, environment);

        var process = git.Process;
        var outputTask = ReadAllAsync(process.StandardOutput.BaseStream, cancellationToken);
        var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);

        try
        {
            using var registration = git.KillOnCancel(cancellationToken);
            await Task.WhenAll(outputTask, errorTask)
                .ConfigureAwait(false);
            await process.WaitForExitAsync(cancellationToken)
                .ConfigureAwait(false);

            // git killed by the cancellation may close its output before the reads see the token: what they read is not the whole output
            cancellationToken.ThrowIfCancellationRequested();

            // both are complete
            byte[] output = await outputTask
                .ConfigureAwait(false);
            string error = await errorTask
                .ConfigureAwait(false);

            return (process.ExitCode, output, error);
        }
        finally
        {
            git.Release(outputTask, errorTask);
        }
    }

    private static async Task<byte[]> ReadAllAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var bytes = new MemoryStream();
        await stream.CopyToAsync(bytes, cancellationToken)
            .ConfigureAwait(false);
        return bytes.ToArray();
    }
}
