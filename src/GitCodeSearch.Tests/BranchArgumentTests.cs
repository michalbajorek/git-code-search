using GitCodeSearch.Model;
using GitCodeSearch.Search.Provider;
using GitCodeSearch.Utilities;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace GitCodeSearch.Tests;

/// <summary>
/// Runs the searches in a branch with the real git: the branch is a revision, never an option.
/// </summary>
public sealed class BranchArgumentTests : IDisposable
{
    private static readonly TimeSpan _timeout = TestData.GitTimeout;

    private readonly TemporaryGitRepository _temporary = new();

    public BranchArgumentTests() => _temporary.Commit("a.txt", "foo\n");

    public void Dispose() => _temporary.Dispose();

    private string OutputFile => Path.Combine(_temporary.Path, "written.txt");

    private IEnumerable<ISearchProvider> CreateProviders(Branch branch)
    {
        var repository = _temporary.Repository;
        yield return new FileContentSearchProvider(TestData.FileContentQuery(branch: branch, repository: repository));
        yield return new CommitMessageSearchProvider(TestData.CommitMessageQuery("Add", branch: branch, repository: repository));
        yield return new CodeHistorySearchProvider(TestData.CodeHistoryQuery(branch: branch, repository: repository));
    }

    [Fact]
    public async Task SearchesFindResultsInABranch()
    {
        foreach (var provider in CreateProviders(new Branch("HEAD")))
        {
            var (_, output, error) = await TestData.Git.ExecuteAsync(_temporary.Repository, provider.GetArguments()).WaitAsync(_timeout);
            var (_, count, countError) = await TestData.Git.ExecuteAsync(_temporary.Repository, provider.GetCountArguments()).WaitAsync(_timeout);

            Assert.Empty(error);
            Assert.Empty(countError);
            Assert.NotEmpty(output.Trim());
            Assert.NotEmpty(count.Trim());
        }
    }

    [Fact]
    public async Task LocalAndRemoteBranchesWithTheSameShortNameSearchDifferentCommits()
    {
        _temporary.RunGit("update-ref", "refs/remotes/origin/topic", "HEAD");
        _temporary.RunGit("checkout", "-b", "origin/topic");
        _temporary.Commit("a.txt", "bar\n");

        var local = new Branch("refs/heads/origin/topic");
        var remote = new Branch("refs/remotes/origin/topic");
        Assert.Equal("origin/topic", local.Name);
        Assert.Empty(local.Remote);
        Assert.Equal("topic", remote.Name);
        Assert.Equal("origin", remote.Remote);
        Assert.NotEqual(local.ToString(), remote.ToString());

        foreach (var branch in new[] { local, remote })
        {
            var query = TestData.FileContentQuery(branch: branch, repository: _temporary.Repository);
            var provider = new FileContentSearchProvider(query);
            var (_, output, error) = await TestData.Git.ExecuteAsync(_temporary.Repository, provider.GetArguments()).WaitAsync(_timeout);
            Assert.Empty(error);
            if (branch == local)
                Assert.Empty(output);
            else
                Assert.True(provider.TryParseSearchResult(output.TrimEnd(), out _));
        }
    }

    [Fact]
    public async Task LocalBranchWithSlashUsesItsConfiguredUpstream()
    {
        _temporary.RunGit("checkout", "-b", "feature/topic");
        _temporary.RunGit("remote", "add", "upstream", _temporary.Path);
        _temporary.RunGit("update-ref", "refs/remotes/upstream/dev", "HEAD");
        _temporary.RunGit("branch", "--set-upstream-to=upstream/dev");
        _temporary.RunGit("branch", "upstream/dev");
        var branch = new Branch("refs/heads/feature/topic");

        var remote = await new RepositoryBranch(_temporary.Repository, branch) { Git = TestData.Git }.ResolveRemoteBranchAsync().WaitAsync(_timeout);

        Assert.Equal("upstream/dev", remote.ToString());
        Assert.Equal("upstream", remote.Remote);
        Assert.Equal("dev", remote.Name);
    }

    [Fact]
    public async Task BranchLookingLikeAnOptionIsNotAnOption()
    {
        // e.g. a favourite branch typed by the user
        foreach (var provider in CreateProviders(new Branch($"--output={OutputFile}")))
        {
            var (_, _, error) = await TestData.Git.ExecuteAsync(_temporary.Repository, provider.GetArguments()).WaitAsync(_timeout);
            await TestData.Git.ExecuteAsync(_temporary.Repository, provider.GetCountArguments()).WaitAsync(_timeout);

            Assert.NotEmpty(error);
            Assert.False(File.Exists(OutputFile), $"{provider.GetType().Name} wrote {OutputFile}");
        }
    }
}
