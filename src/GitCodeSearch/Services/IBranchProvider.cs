using GitCodeSearch.Model;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Services;

internal interface IBranchProvider
{
    /// <summary>
    /// Branches of the active repositories, including the ones the invalid branch regex leaves out.
    /// </summary>
    Task<HashSet<string>> GetAllBranchesAsync(IReadOnlyList<Repository> repositories, CancellationToken cancellationToken = default);

    /// <summary>
    /// Branches of the active repositories without the ones the invalid branch regex leaves out.
    /// </summary>
    Task<HashSet<string>> GetVisibleBranchesAsync(IReadOnlyList<Repository> repositories, CancellationToken cancellationToken = default);
}
