using GitCodeSearch.Model;
using GitCodeSearch.Search.Result;
using System;
using System.IO;
using System.Threading.Tasks;

namespace GitCodeSearch.Tests;

public sealed class FileContentProviderTests : IDisposable
{
    private static readonly TimeSpan _timeout = TestData.GitTimeout;

    private readonly TemporaryGitRepository _temporary = new();

    public void Dispose() => _temporary.Dispose();

    private string FilePath => Path.Combine(_temporary.Path, "a.txt");

    private FileContentSearchResult FileResult(Branch branch) =>
        new("first", "a.txt", 1, 1, 5, TestData.FileContentQuery(branch: branch, repository: _temporary.Repository));

    private CodeHistorySearchResult HistoryResult(FileChangeType changeType, string parentHash = "HEAD~1", string path = "a.txt", string oldPath = "a.txt") =>
        new("Change", "HEAD", "HEAD", parentHash, "Test", DateTime.Now, changeType, path, oldPath, TestData.CodeHistoryQuery(repository: _temporary.Repository));

    [Fact]
    public async Task ReadsTheWorkingTreeOrTheBranch()
    {
        _temporary.Commit("a.txt", "first\n");
        File.WriteAllText(FilePath, "changed\n");

        Assert.Equal("changed\n", await TestData.FileContentProvider.GetContentAsync(FileResult(Branch.Empty)).WaitAsync(_timeout));
        Assert.Equal("first\n", await TestData.FileContentProvider.GetContentAsync(FileResult(new Branch("HEAD"))).WaitAsync(_timeout));
    }

    [Fact]
    public async Task ReadsHeadForAFileGoneFromTheWorkingTree()
    {
        _temporary.Commit("a.txt", "first\n");
        File.Delete(FilePath);

        Assert.Equal("first\n", await TestData.FileContentProvider.GetContentAsync(FileResult(Branch.Empty)).WaitAsync(_timeout));
    }

    [Fact]
    public async Task ReadsBothSidesOfAChange()
    {
        _temporary.Commit("a.txt", "first\n");
        _temporary.Commit("a.txt", "second\n");

        Assert.Equal(("first\n", "second\n"), await TestData.FileContentProvider.GetChangeAsync(HistoryResult(FileChangeType.Modified)).WaitAsync(_timeout));
    }

    [Fact]
    public async Task ReadsARenamedFileFromItsOldPath()
    {
        _temporary.Commit("a.txt", "first\n");
        _temporary.RunGit("mv", "a.txt", "b.txt");
        _temporary.CommitStaged("Rename a.txt");

        var change = await TestData.FileContentProvider.GetChangeAsync(HistoryResult(FileChangeType.Renamed, path: "b.txt")).WaitAsync(_timeout);

        Assert.Equal(("first\n", "first\n"), change);
    }

    [Fact]
    public async Task MissingSideOfAChangeIsEmpty()
    {
        _temporary.Commit("a.txt", "first\n");

        // the first commit has no parent
        Assert.Equal(("", "first\n"), await TestData.FileContentProvider.GetChangeAsync(HistoryResult(FileChangeType.Added, parentHash: "")).WaitAsync(_timeout));

        _temporary.RunGit("rm", "--quiet", "a.txt");
        _temporary.CommitStaged("Delete a.txt");

        Assert.Equal(("first\n", ""), await TestData.FileContentProvider.GetChangeAsync(HistoryResult(FileChangeType.Deleted)).WaitAsync(_timeout));
    }
}
