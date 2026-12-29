using GitCodeSearch.Git;
using System.Threading.Tasks;

namespace GitCodeSearch.Model;

internal record RepositoryBranch(Repository Repository, Branch Branch)
{
    public required IGitProcess Git { get; init; }

    private const string DefaultRemote = "origin";

    /// <summary>
    /// The web page of the remote of the branch, null when the remote has none (e.g. a local path) or there is no remote.
    /// </summary>
    public async Task<RemoteRepository?> GetRemoteRepositoryAsync()
    {
        return await GetRemoteRepositoryAsync(await ResolveRemoteBranchAsync().ConfigureAwait(false))
            .ConfigureAwait(false);
    }

    public async Task<RemoteRepository?> GetRemoteRepositoryAsync(Branch remoteBranch)
    {
        return RemoteRepository.FromRemoteUrl(await Git.GetOutputAsync(Repository, ["remote", "get-url", remoteBranch.Remote])
            .ConfigureAwait(false));
    }

    public async Task<Branch> ResolveRemoteBranchAsync()
    {
        if (!string.IsNullOrEmpty(Branch.Remote))
        {
            return Branch;
        }

        string localBranch = Branch == Branch.Empty
            ? (await Git.GetOutputAsync(Repository, ["rev-parse", "--abbrev-ref", "HEAD"]).ConfigureAwait(false)).Trim()
            : Branch.Name;

        // An abbreviated upstream can start with "remotes/" when a local branch has the same short name.
        string upstream = (await Git.GetOutputAsync(Repository, ["rev-parse", "--verify", "--symbolic-full-name", "--end-of-options", $"{localBranch}@{{u}}"]).ConfigureAwait(false)).Trim();

        return new Branch(string.IsNullOrEmpty(upstream) ? $"{DefaultRemote}/{localBranch}" : upstream);
    }
}
