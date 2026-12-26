using GitCodeSearch.Model;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace GitCodeSearch.Tests;

public sealed class RepositoriesTests : IDisposable
{
    // more than are read at once
    private readonly TemporaryGitRepository[] _repositories = [.. Enumerable.Range(0, 6).Select(_ => new TemporaryGitRepository())];

    public void Dispose()
    {
        foreach (var repository in _repositories)
            repository.Dispose();
    }

    [Fact]
    public async Task GetAllBranchNames_JoinsTheBranchesOfTheActiveRepositories()
    {
        var repositories = new Repositories();
        for (int i = 0; i < _repositories.Length; i++)
        {
            _repositories[i].Commit("a.txt", "a");
            _repositories[i].RunGit("update-ref", "refs/remotes/origin/main", "HEAD");
            _repositories[i].RunGit("update-ref", $"refs/remotes/origin/only-{i}", "HEAD");
            repositories.Add(_repositories[i].Repository);
        }
        _repositories[2].Repository.Active = false;

        var branches = await repositories.GetAllBranchNamesAsync();

        Assert.Equal(
            ["origin/main", "origin/only-0", "origin/only-1", "origin/only-3", "origin/only-4", "origin/only-5"],
            branches.Order(StringComparer.Ordinal));
    }
}
