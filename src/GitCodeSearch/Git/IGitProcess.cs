using GitCodeSearch.Model;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Git;

internal interface IGitProcess
{
    /// <summary>
    /// Streams stdout as UTF-8 text, one line at a time, without line endings.
    /// After the last line, if Git exited with a nonzero code, <paramref name="onError"/> receives any nonblank stderr.
    /// </summary>
    IAsyncEnumerable<string> StreamLinesAsync(Repository repository, IEnumerable<string> arguments,
        Action<string>? onError = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Streams stdout as raw bytes, one line at a time, without line endings.
    /// Use this for git grep matches, which retain the encoding of each file.
    /// After the last line, if Git exited with a nonzero code, <paramref name="onError"/> receives any nonblank stderr.
    /// </summary>
    IAsyncEnumerable<byte[]> StreamByteLinesAsync(Repository repository, IEnumerable<string> arguments,
        Action<string>? onError = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns stdout as UTF-8, regardless of the exit code.
    /// </summary>
    Task<string> GetOutputAsync(Repository repository, IEnumerable<string> arguments, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns stdout unchanged, including any line endings.
    /// </summary>
    Task<byte[]> GetOutputBytesAsync(Repository repository, IEnumerable<string> arguments, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns both output streams, including diagnostics written to stderr on success.
    /// </summary>
    Task<GitResult> ExecuteAsync(Repository repository, IEnumerable<string> arguments,
        IReadOnlyDictionary<string, string>? environment = null, CancellationToken cancellationToken = default);
}
