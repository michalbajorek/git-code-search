using GitCodeSearch.Model;
using GitCodeSearch.Services.Implementations;
using System;
using System.IO;

namespace GitCodeSearch.Tests;

public sealed class RepositoryTests : IDisposable
{
    private readonly TemporaryGitRepository _temporary = new();

    public RepositoryTests()
    {
        _temporary.Commit("a.txt", "a\n");
    }

    public void Dispose() => _temporary.Dispose();

    private string MainGitDirectory => Path.Combine(_temporary.Path, ".git");

    [Fact]
    public void RepositoryIsActive()
    {
        Assert.True(_temporary.Repository.IsActiveRepository());
        Assert.Equal(MainGitDirectory, RepositoryStatusProvider.GetCommonGitDirectory(_temporary.Path));
    }

    [Fact]
    public void WorktreeIsActiveAndSharesTheGitDirectory()
    {
        string worktree = Path.Combine(_temporary.RootDirectory, "worktree");
        _temporary.RunGit("worktree", "add", "--quiet", worktree);

        Assert.True(File.Exists(Path.Combine(worktree, ".git")));
        Assert.True(new Repository(worktree, true).IsActiveRepository());
        Assert.Equal(Path.GetFullPath(MainGitDirectory), Path.GetFullPath(RepositoryStatusProvider.GetCommonGitDirectory(worktree)!));
    }

    [Fact]
    public void SubmoduleUsesItsOwnGitDirectory()
    {
        // a submodule has a .git file with a relative path and no commondir file
        string submodule = Path.Combine(_temporary.Path, "module");
        string moduleGitDirectory = Path.Combine(MainGitDirectory, "modules", "module");
        Directory.CreateDirectory(submodule);
        Directory.CreateDirectory(moduleGitDirectory);
        File.WriteAllText(Path.Combine(submodule, ".git"), "gitdir: ../.git/modules/module\n");

        Assert.True(Repository.IsGitRepository(submodule));
        Assert.Equal(Path.GetFullPath(moduleGitDirectory), RepositoryStatusProvider.GetCommonGitDirectory(submodule));
    }

    [Fact]
    public void DirectoryWithoutGitIsNotARepository()
    {
        string directory = Path.Combine(_temporary.RootDirectory, "plain");
        Directory.CreateDirectory(directory);

        Assert.False(Repository.IsGitRepository(directory));
        Assert.Null(RepositoryStatusProvider.GetCommonGitDirectory(directory));
        Assert.False(Repository.IsGitRepository(Path.Combine(_temporary.RootDirectory, "missing")));
        Assert.False(Repository.IsGitRepository(null));
    }

    [Fact]
    public void InvalidGitFileGivesNoGitDirectory()
    {
        string directory = Path.Combine(_temporary.RootDirectory, "broken");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, ".git"), "not a git file");

        Assert.Null(RepositoryStatusProvider.GetCommonGitDirectory(directory));
    }
}
