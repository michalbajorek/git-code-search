using GitCodeSearch.Model;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Services;

/// <summary>
/// Tells which remote repository a branch belongs to and what of the local repository the remotes have.
/// </summary>
internal interface IRemoteRepositoryProvider
{
    /// <summary>
    /// The web page of the remote of the branch, null when the remote has none (e.g. a local path) or there is no remote.
    /// </summary>
    Task<RemoteRepository?> GetRemoteRepositoryAsync(RepositoryBranch repositoryBranch, CancellationToken cancellationToken = default);

    /// <summary>
    /// The same for a branch already resolved by <see cref="ResolveRemoteBranchAsync"/>.
    /// </summary>
    Task<RemoteRepository?> GetRemoteRepositoryAsync(Repository repository, Branch remoteBranch, CancellationToken cancellationToken = default);

    /// <summary>
    /// The branch itself when it is a remote one, else its upstream; without an upstream, the branch of the same name in "origin".
    /// </summary>
    Task<Branch> ResolveRemoteBranchAsync(RepositoryBranch repositoryBranch, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether a remote branch contains the commit, so the remote repository has a page for it; false for a commit not pushed yet.
    /// </summary>
    /// <param name="hash">The full hash of the commit: it does not look like an option.</param>
    Task<bool> IsCommitOnRemoteBranchAsync(Repository repository, string hash, CancellationToken cancellationToken = default);
}
