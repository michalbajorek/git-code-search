using GitCodeSearch.Git;
using GitCodeSearch.Model;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Services.Implementations;

internal sealed class RemoteRepositoryProvider(IGitProcess gitProcess) : IRemoteRepositoryProvider
{
    private const string DefaultRemote = "origin";

    public async Task<RemoteRepository?> GetRemoteRepositoryAsync(RepositoryBranch repositoryBranch, CancellationToken cancellationToken = default)
    {
        var remoteBranch = await ResolveRemoteBranchAsync(repositoryBranch, cancellationToken)
            .ConfigureAwait(false);
        return await GetRemoteRepositoryAsync(repositoryBranch.Repository, remoteBranch, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<RemoteRepository?> GetRemoteRepositoryAsync(Repository repository, Branch remoteBranch, CancellationToken cancellationToken = default)
    {
        return RemoteRepository.FromRemoteUrl(await gitProcess.GetOutputAsync(repository, ["remote", "get-url", remoteBranch.Remote], cancellationToken)
            .ConfigureAwait(false));
    }

    public async Task<Branch> ResolveRemoteBranchAsync(RepositoryBranch repositoryBranch, CancellationToken cancellationToken = default)
    {
        var (repository, branch) = repositoryBranch;

        if (!string.IsNullOrEmpty(branch.Remote))
        {
            return branch;
        }

        string localBranch = branch == Branch.Empty
            ? (await gitProcess.GetOutputAsync(repository, ["rev-parse", "--abbrev-ref", "HEAD"], cancellationToken).ConfigureAwait(false)).Trim()
            : branch.Name;

        // An abbreviated upstream can start with "remotes/" when a local branch has the same short name.
        string upstream = (await gitProcess.GetOutputAsync(repository,
            ["rev-parse", "--verify", "--symbolic-full-name", "--end-of-options", $"{localBranch}@{{u}}"], cancellationToken).ConfigureAwait(false)).Trim();

        return new Branch(string.IsNullOrEmpty(upstream) ? $"{DefaultRemote}/{localBranch}" : upstream);
    }

    public async Task<bool> IsCommitOnRemoteBranchAsync(Repository repository, string hash, CancellationToken cancellationToken = default)
    {
        await foreach (string _ in gitProcess.StreamLinesAsync(repository, ["branch", "-r", "--contains", hash], cancellationToken: cancellationToken)
            .ConfigureAwait(false))
        {
            return true;
        }

        // the lines of a cancelled git just end, which does not mean that no branch has the commit
        cancellationToken.ThrowIfCancellationRequested();
        return false;
    }
}
