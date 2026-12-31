using GitCodeSearch.Model;
using GitCodeSearch.Search.Result;
using System;
using System.Threading.Tasks;

namespace GitCodeSearch.Tests;

public sealed class RemoteRepositoryProviderTests : IDisposable
{
    private static readonly TimeSpan _timeout = TestData.GitTimeout;

    private readonly TemporaryGitRepository _temporary = new();

    public RemoteRepositoryProviderTests() => _temporary.Commit("a.txt", "first\n");

    public void Dispose() => _temporary.Dispose();

    private RepositoryBranch RepositoryBranch(string revision) => new(_temporary.Repository, new Branch(revision));

    [Fact]
    public async Task LocalBranchWithSlashUsesItsConfiguredUpstream()
    {
        _temporary.RunGit("checkout", "-b", "feature/topic");
        _temporary.RunGit("remote", "add", "upstream", _temporary.Path);
        _temporary.RunGit("update-ref", "refs/remotes/upstream/dev", "HEAD");
        _temporary.RunGit("branch", "--set-upstream-to=upstream/dev");
        _temporary.RunGit("branch", "upstream/dev");

        var remote = await TestData.RemoteRepositoryProvider.ResolveRemoteBranchAsync(RepositoryBranch("refs/heads/feature/topic")).WaitAsync(_timeout);

        Assert.Equal("upstream/dev", remote.ToString());
        Assert.Equal("upstream", remote.Remote);
        Assert.Equal("dev", remote.Name);
    }

    [Theory]
    [InlineData("", "https://github.com/org/repo")]
    [InlineData("refs/remotes/fork/main", "https://github.com/fork/repo")]
    public async Task GivesTheRemoteOfTheBranch(string revision, string expected)
    {
        _temporary.RunGit("remote", "add", "origin", "https://github.com/org/repo.git");
        _temporary.RunGit("remote", "add", "fork", "https://github.com/fork/repo.git");

        var remote = await TestData.RemoteRepositoryProvider.GetRemoteRepositoryAsync(RepositoryBranch(revision)).WaitAsync(_timeout);

        Assert.Equal(expected, remote?.WebUrl);
    }

    [Fact]
    public async Task GivesNoRemoteForARepositoryWithoutOne()
    {
        Assert.Null(await TestData.RemoteRepositoryProvider.GetRemoteRepositoryAsync(RepositoryBranch("")).WaitAsync(_timeout));
    }

    [Fact]
    public async Task TellsWhetherACommitIsPushed()
    {
        var repository = _temporary.Repository;
        var blame = await TestData.BlameProvider.GetBlameAsync(
            new FileContentSearchResult("first", "a.txt", 1, 1, 5, TestData.FileContentQuery(repository: repository))).WaitAsync(_timeout);
        Assert.NotNull(blame);

        Assert.False(await TestData.RemoteRepositoryProvider.IsCommitOnRemoteBranchAsync(repository, blame.Hash).WaitAsync(_timeout));

        // as if fetched from a remote which has the commit
        _temporary.RunGit("update-ref", "refs/remotes/origin/main", blame.Hash);

        Assert.True(await TestData.RemoteRepositoryProvider.IsCommitOnRemoteBranchAsync(repository, blame.Hash).WaitAsync(_timeout));
    }
}
