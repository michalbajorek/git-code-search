using GitCodeSearch.Model;
using System;
using System.Diagnostics;
using System.IO;

namespace GitCodeSearch.Tests;

public sealed class RepositoryFinderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("GitCodeSearchFinder").FullName;

    public void Dispose()
    {
        // a junction is removed as a folder, its target stays; the tests create them in the root only
        foreach (var folder in Directory.GetDirectories(_root))
        {
            if (new DirectoryInfo(folder).Attributes.HasFlag(FileAttributes.ReparsePoint))
                Directory.Delete(folder);
        }

        Directory.Delete(_root, recursive: true);
    }

    private string CreateRepository(string relativePath)
    {
        string path = Path.Combine(_root, relativePath);
        Directory.CreateDirectory(Path.Combine(path, ".git"));
        return path;
    }

    private void CreateJunction(string relativePath, string target)
    {
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c mklink /J \"{Path.Combine(_root, relativePath)}\" \"{target}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true
        })!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    [Fact]
    public void FindsRepositoriesInSubfoldersInOrder()
    {
        string b = CreateRepository(@"group\b");
        string a = CreateRepository(@"group\a");
        string c = CreateRepository("c");
        Directory.CreateDirectory(Path.Combine(_root, "empty"));

        Assert.Equal([c, a, b], RepositoryFinder.Find(_root));
    }

    [Fact]
    public void DoesNotLookIntoRepositoriesOrPackages()
    {
        string outer = CreateRepository("outer");
        CreateRepository(@"outer\inner");
        CreateRepository(@"web\node_modules\package");

        Assert.Equal([outer], RepositoryFinder.Find(_root));
    }

    [Fact]
    public void FindsRepositoriesInHiddenFolders()
    {
        string hidden = Path.Combine(_root, "hidden");
        Directory.CreateDirectory(hidden);
        File.SetAttributes(hidden, FileAttributes.Directory | FileAttributes.Hidden);
        string repository = CreateRepository(@"hidden\repo");

        Assert.Equal([repository], RepositoryFinder.Find(_root));
    }

    [Fact]
    public void AddsALinkedRepositoryButDoesNotFollowLinkedFolders()
    {
        string repository = CreateRepository("repo");
        // a junction to its own parent, as "Application Data" in the user profile
        CreateJunction("loop", _root);
        CreateJunction("linked", repository);

        Assert.Equal([Path.Combine(_root, "linked"), repository], RepositoryFinder.Find(_root));
    }
}
