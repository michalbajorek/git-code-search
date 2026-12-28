using GitCodeSearch.Model;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Services;

internal interface IRepositoryFetcher
{
    /// <summary>
    /// Fetches one repository, also an inactive one. Only a cancellation throws.
    /// </summary>
    /// <param name="interactive">When false, git fails instead of asking for credentials.</param>
    /// <returns>Why the fetch failed (the error output of git, or why git could not be run), null when it succeeded.</returns>
    Task<string?> FetchAsync(Repository repository, bool interactive = true, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fetches the active repositories one by one; why a fetch failed is kept in <see cref="Repository.FetchError"/>.
    /// </summary>
    /// <param name="repositories">A copy of the list of the settings, which may replace it while the fetch runs.</param>
    /// <param name="onProgress">Called on the calling thread with each repository, and with null before the first and after the last one.</param>
    /// <param name="interactive">When false, git fails instead of asking for credentials.</param>
    /// <param name="timeout">How long a fetch of one repository may take, e.g. one waiting for an answer nobody gives; null for no limit.
    /// A fetch which takes longer fails, and the next repository is fetched.</param>
    Task FetchAllAsync(IReadOnlyList<Repository> repositories, Action<Repository?> onProgress,
        bool interactive = true, TimeSpan? timeout = null, CancellationToken cancellationToken = default);
}
