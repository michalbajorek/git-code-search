using GitCodeSearch.Model;
using Microsoft.Win32.SafeHandles;
using System;
using System.Buffers;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Utilities;

/// <summary>
/// Runs git in a repository. Both output streams are always read while git runs:
/// a stream nobody reads fills its pipe buffer (a few kB) and git then waits forever.
/// A cancelled or abandoned git is killed and nothing waits for it: a process started by git
/// can keep its output open long after git itself was killed.
/// </summary>
internal static partial class GitProcess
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
    public static async IAsyncEnumerable<string> RunLinesAsync(Repository repository, IEnumerable<string> arguments,
        Action<string>? onError = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var line in RunByteLinesAsync(repository, arguments, onError, cancellationToken)
            .ConfigureAwait(false))
            yield return Encoding.UTF8.GetString(line);
    }

    /// <summary>
    /// Returns the output lines of git as bytes, without the line end ("\n" or "\r\n"). For output which holds the text of files,
    /// which git gives in the encoding of the file, e.g. the lines git grep found; see <see cref="TextDecoding"/>.
    /// Its error output is not a line: when git fails, it goes to <paramref name="onError"/>.
    /// </summary>
    public static async IAsyncEnumerable<byte[]> RunByteLinesAsync(Repository repository, IEnumerable<string> arguments,
        Action<string>? onError = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var git = RunningGit.Start(repository, arguments);

        if (git == null)
            yield break;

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

    public static async Task<string> RunAsync(Repository repository, IEnumerable<string> arguments, CancellationToken cancellationToken = default)
    {
        return (await RunWithErrorAsync(repository, arguments, cancellationToken: cancellationToken).ConfigureAwait(false)).Output;
    }

    /// <summary>
    /// Returns a file at a revision, e.g. "HEAD" or a commit, decoded in the encoding of the file (see <see cref="TextDecoding"/>);
    /// empty when it is not there. The revision comes after "--end-of-options", a branch typed by the user is never an option.
    /// </summary>
    public static async Task<string> ReadFileAsync(Repository repository, string revision, string path, CancellationToken cancellationToken = default)
    {
        var (output, _) = await RunCoreAsync(repository, ["show", "--end-of-options", $"{revision}:{path}"], null, cancellationToken)
            .ConfigureAwait(false);
        return TextDecoding.DecodeFile(output);
    }

    /// <summary>
    /// Runs git and returns its output and, if it failed, its error output.
    /// </summary>
    /// <param name="environment">Variables set for git and the processes it starts, in addition to those of the application.</param>
    public static async Task<(string Output, string Error)> RunWithErrorAsync(Repository repository, IEnumerable<string> arguments,
        IReadOnlyDictionary<string, string>? environment = null, CancellationToken cancellationToken = default)
    {
        var (output, error) = await RunCoreAsync(repository, arguments, environment, cancellationToken)
            .ConfigureAwait(false);
        return (Encoding.UTF8.GetString(output), error);
    }

    /// <summary>
    /// Runs git and returns its output as bytes and, if it failed, its error output; for output with paths separated by NUL (-z).
    /// </summary>
    public static Task<(byte[] Output, string Error)> RunBytesAsync(Repository repository, IEnumerable<string> arguments, CancellationToken cancellationToken = default) =>
        RunCoreAsync(repository, arguments, null, cancellationToken);

    /// <summary>
    /// Reads blobs with one "git cat-file --batch": the names go to its input while their content is read from its output.
    /// A blob larger than <paramref name="maxSize"/>, or one git has not, comes with null content.
    /// </summary>
    public static async IAsyncEnumerable<(string Blob, byte[]? Content)> ReadBlobsAsync(Repository repository, IReadOnlyList<string> blobs, long maxSize,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (blobs.Count == 0)
            yield break;

        var git = RunningGit.Start(repository, ["cat-file", "--batch"], redirectInput: true);

        if (git == null)
            yield break;

        var process = git.Process;
        var errorTask = process.StandardError.ReadToEndAsync(CancellationToken.None);
        var inputTask = WriteBlobNamesAsync(process.StandardInput, blobs, cancellationToken);

        try
        {
            using var registration = git.KillOnCancel(cancellationToken);
            var output = new BatchReader(process.StandardOutput.BaseStream);

            foreach (string blob in blobs)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // "<name> <type> <size>" or "<name> missing"
                string? header = await output.ReadLineAsync(cancellationToken).ConfigureAwait(false);

                if (header == null)
                    yield break;

                var parts = header.Split(' ');

                if (parts.Length != 3 || !long.TryParse(parts[2], System.Globalization.CultureInfo.InvariantCulture, out long size))
                {
                    yield return (blob, null);
                    continue;
                }

                byte[]? content = size <= maxSize ? new byte[size] : null;
                await output.ReadExactlyAsync(content, size, cancellationToken).ConfigureAwait(false);
                // the line end after the content
                await output.ReadExactlyAsync(null, 1, cancellationToken).ConfigureAwait(false);

                yield return (blob, parts[1] == "blob" ? content : null);
            }
        }
        finally
        {
            git.Release(errorTask, inputTask);
        }
    }

    private static async Task WriteBlobNamesAsync(StreamWriter input, IReadOnlyList<string> blobs, CancellationToken cancellationToken)
    {
        // git reads "\n" ends; StreamWriter of a process writes no BOM
        input.NewLine = "\n";

        try
        {
            foreach (string blob in blobs)
                await input.WriteLineAsync(blob.AsMemory(), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            input.Close();
        }
    }

    /// <summary>
    /// Reads lines and exact numbers of bytes from the output of "git cat-file --batch".
    /// </summary>
    private sealed class BatchReader(Stream stream)
    {
        private readonly byte[] buffer_ = new byte[64 * 1024];
        private int start_;
        private int end_;

        private async Task<bool> FillAsync(CancellationToken cancellationToken)
        {
            if (start_ < end_)
                return true;

            start_ = 0;
            end_ = await stream.ReadAsync(buffer_, cancellationToken).ConfigureAwait(false);
            return end_ > 0;
        }

        public async Task<string?> ReadLineAsync(CancellationToken cancellationToken)
        {
            var line = new List<byte>();

            while (await FillAsync(cancellationToken).ConfigureAwait(false))
            {
                int newLine = Array.IndexOf(buffer_, (byte)'\n', start_, end_ - start_);

                if (newLine >= 0)
                {
                    line.AddRange(buffer_.AsSpan(start_, newLine - start_));
                    start_ = newLine + 1;
                    return Encoding.UTF8.GetString([.. line]);
                }

                line.AddRange(buffer_.AsSpan(start_, end_ - start_));
                start_ = end_;
            }

            return null;
        }

        /// <param name="target">Where the bytes go, null to skip them.</param>
        public async Task ReadExactlyAsync(byte[]? target, long count, CancellationToken cancellationToken)
        {
            long done = 0;

            while (done < count)
            {
                if (!await FillAsync(cancellationToken).ConfigureAwait(false))
                    throw new EndOfStreamException("git cat-file ended within a blob.");

                int length = (int)Math.Min(end_ - start_, count - done);
                if (target != null)
                    buffer_.AsSpan(start_, length).CopyTo(target.AsSpan((int)done, length));

                start_ += length;
                done += length;
            }
        }
    }

    /// <summary>
    /// Runs git and returns its output as bytes and, if it failed, its error output.
    /// </summary>
    private static async Task<(byte[] Output, string Error)> RunCoreAsync(Repository repository, IEnumerable<string> arguments,
        IReadOnlyDictionary<string, string>? environment, CancellationToken cancellationToken)
    {
        var git = RunningGit.Start(repository, arguments, environment);

        if (git == null)
            return ([], string.Empty);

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

            // both are complete
            byte[] output = await outputTask
                .ConfigureAwait(false);
            string error = await errorTask
                .ConfigureAwait(false);

            return (output, process.ExitCode != 0 ? error : string.Empty);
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

    /// <summary>
    /// Runs git for its effect; returns its error output if it failed.
    /// </summary>
    public static async Task<string> RunVoidAsync(Repository repository, IEnumerable<string> arguments,
        IReadOnlyDictionary<string, string>? environment = null, CancellationToken cancellationToken = default)
    {
        return (await RunWithErrorAsync(repository, arguments, environment, cancellationToken).ConfigureAwait(false)).Error;
    }

    /// <summary>
    /// A git process in a job object of its own, so killing it kills the processes it started too.
    /// "git" is usually Git for Windows' cmd\git.exe, which runs the real git.exe as its child, and git may run a shell, a remote helper etc.
    /// Process.Kill(entireProcessTree) would look through all processes of the system instead, which throws and catches an exception
    /// for every process it may not open: hundreds per kill, each of which stops the application for a moment under a debugger.
    /// </summary>
    private sealed class RunningGit
    {
        private readonly SafeJobHandle? job_;

        private RunningGit(Process process, SafeJobHandle? job)
        {
            Process = process;
            job_ = job;
        }

        public Process Process { get; }

        public static RunningGit? Start(Repository repository, IEnumerable<string> arguments, IReadOnlyDictionary<string, string>? environment = null,
            bool redirectInput = false)
        {
            // by default git writes a path with non-ASCII characters quoted and octal-escaped ("za\305\274..."), which no file has
            var psi = new ProcessStartInfo("git", ["-c", "core.quotePath=false", .. arguments])
            {
                WorkingDirectory = repository.Path,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = redirectInput,
                StandardInputEncoding = redirectInput ? new UTF8Encoding(false) : null,
                CreateNoWindow = true
            };

            if (environment != null)
            {
                foreach (var (name, value) in environment)
                    psi.Environment[name] = value;
            }

            var process = Process.Start(psi);

            if (process == null)
                return null;

            // the processes git starts from now on belong to the job too
            return new RunningGit(process, CreateJob(process));
        }

        public CancellationTokenRegistration KillOnCancel(CancellationToken cancellationToken) =>
            cancellationToken.Register(Kill);

        /// <summary>
        /// Disposes a finished git; one still running (cancelled, or its output abandoned) is killed first.
        /// The reads of its output are not waited for, they end when the last process holding the output ends.
        /// A finished git keeps the processes it left running, e.g. a background daemon.
        /// </summary>
        public void Release(params Task[] reads)
        {
            foreach (var read in reads)
                Observe(read);

            if (!HasExited())
                Kill();

            job_?.Dispose();
            Process.Dispose();
        }

        /// <summary>
        /// Ends git and the processes it started, e.g. the remote helper of a fetch.
        /// </summary>
        private void Kill()
        {
            try
            {
                if (job_ != null && !job_.IsClosed && TerminateJobObject(job_, 1))
                    return;

                if (!Process.HasExited)
                    Process.Kill();
            }
            catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or System.ComponentModel.Win32Exception)
            {
                Debug.WriteLine($"Failed to kill git process: {ex.Message}");
            }
        }

        private bool HasExited()
        {
            try
            {
                return Process.HasExited;
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Returns null if the process cannot be put into a job; it is then killed alone.
        /// </summary>
        private static SafeJobHandle? CreateJob(Process process)
        {
            var job = CreateJobObject(nint.Zero, null);

            if (job.IsInvalid)
            {
                job.Dispose();
                return null;
            }

            if (!AssignProcessToJobObject(job, process.SafeHandle))
            {
                Debug.WriteLine($"Failed to put git into a job: {Marshal.GetLastPInvokeError()}");
                job.Dispose();
                return null;
            }

            return job;
        }

        private static void Observe(Task task)
        {
            task.ContinueWith(t => Debug.WriteLine($"Reading the output of git failed: {t.Exception?.InnerException?.Message}"),
                CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }

    private sealed class SafeJobHandle() : SafeHandleZeroOrMinusOneIsInvalid(ownsHandle: true)
    {
        protected override bool ReleaseHandle() => CloseHandle(handle);
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll", EntryPoint = "CreateJobObjectW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeJobHandle CreateJobObject(nint jobAttributes, string? name);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AssignProcessToJobObject(SafeJobHandle job, SafeProcessHandle process);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TerminateJobObject(SafeJobHandle job, uint exitCode);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
