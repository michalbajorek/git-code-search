using GitCodeSearch.Model;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Services;

/// <summary>
/// Reads full local and remote refs of many repositories, e.g. "refs/heads/main". A branch which several of them have is given once.
/// Both methods throw when git cannot be started, and when they are cancelled, instead of giving the branches read so far.
/// A repository in which git fails gives no branches.
/// </summary>
internal interface IBranchProvider
{
    IAsyncEnumerable<string> GetBranchesAsync(Repository repository, CancellationToken cancellationToken = default);

    /// <summary>
    /// Local and remote branches of the active repositories, including the ones the invalid branch regex of the settings leaves out.
    /// </summary>
    /// <param name="repositories">A copy of the list of the settings, which may replace it while the branches are read.</param>
    Task<HashSet<string>> GetAllBranchesAsync(IReadOnlyList<Repository> repositories, CancellationToken cancellationToken = default);

    /// <summary>
    /// Local and remote branches of the active repositories without the ones the invalid branch regex of the settings leaves out;
    /// an empty or invalid regex leaves out none.
    /// </summary>
    /// <param name="repositories">A copy of the list of the settings, which may replace it while the branches are read.</param>
    /// <exception cref="System.Text.RegularExpressions.RegexMatchTimeoutException">The regex took too long for a branch.</exception>
    Task<HashSet<string>> GetVisibleBranchesAsync(IReadOnlyList<Repository> repositories, CancellationToken cancellationToken = default);
}
