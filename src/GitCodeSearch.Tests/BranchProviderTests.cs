using GitCodeSearch.Model;
using GitCodeSearch.Services.Implementations;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace GitCodeSearch.Tests;

public sealed class BranchProviderTests : IDisposable
{
    // more than are read at once
    private readonly TemporaryGitRepository[] _repositories = [.. Enumerable.Range(0, 6).Select(_ => new TemporaryGitRepository())];

    public void Dispose()
    {
        foreach (var repository in _repositories)
            repository.Dispose();
    }

    [Fact]
    public async Task GetAllBranches_JoinsTheBranchesOfTheActiveRepositories()
    {
        var repositories = new List<Repository>();
        for (int i = 0; i < _repositories.Length; i++)
        {
            _repositories[i].Commit("a.txt", "a");
            _repositories[i].RunGit("branch", "-M", "main");
            _repositories[i].RunGit("update-ref", "refs/remotes/origin/main", "HEAD");
            _repositories[i].RunGit("symbolic-ref", "refs/remotes/origin/HEAD", "refs/remotes/origin/main");
            _repositories[i].RunGit("update-ref", $"refs/remotes/origin/only-{i}", "HEAD");
            repositories.Add(_repositories[i].Repository);
        }
        _repositories[2].Repository.Active = false;

        var provider = new BranchProvider(new RegexProvider(NullLogger<RegexProvider>.Instance), new Settings());
        var branches = await provider.GetAllBranchesAsync(repositories);

        Assert.Equal(
            ["refs/heads/main", "refs/remotes/origin/main", "refs/remotes/origin/only-0", "refs/remotes/origin/only-1",
                "refs/remotes/origin/only-3", "refs/remotes/origin/only-4", "refs/remotes/origin/only-5"],
            branches.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task GetBranches_CancelledBeforeTheStartThrows()
    {
        var provider = new BranchProvider(new RegexProvider(NullLogger<RegexProvider>.Instance), new Settings());
        List<Repository> repositories = [_repositories[0].Repository];
        var cancelled = new CancellationToken(canceled: true);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.GetAllBranchesAsync(repositories, cancelled));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.GetVisibleBranchesAsync(repositories, cancelled));
    }

    [Fact]
    public async Task GetBranches_CancelledWhileReadingThrowsInsteadOfGivingSomeOfThem()
    {
        _repositories[0].Commit("a.txt", "a");
        _repositories[0].RunGit("branch", "-M", "feature/local");
        _repositories[0].RunGit("update-ref", "refs/remotes/origin/a", "HEAD");
        _repositories[0].RunGit("update-ref", "refs/remotes/origin/b", "HEAD");
        using var cts = new CancellationTokenSource();
        List<string> branches = [];

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var branch in BranchProvider.GetBranchesAsync(_repositories[0].Repository, cts.Token))
            {
                branches.Add(branch);
                cts.Cancel();
            }
        });

        Assert.Equal(["refs/heads/feature/local"], branches);
    }
}
