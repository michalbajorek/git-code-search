using GitCodeSearch.Model;
using GitCodeSearch.Search.Result;
using GitCodeSearch.Services.Implementations;
using System;
using System.IO;
using System.Threading.Tasks;

namespace GitCodeSearch.Tests;

public sealed class BlameProviderTests : IDisposable
{
    private static readonly TimeSpan _timeout = TestData.GitTimeout;

    private readonly TemporaryGitRepository _temporary = new();

    public void Dispose() => _temporary.Dispose();

    private string FilePath => Path.Combine(_temporary.Path, "a.txt");

    private Task<LineBlame?> GetBlameAsync(int line, Branch? branch = null) =>
        TestData.BlameProvider.GetBlameAsync(new FileContentSearchResult("text", "a.txt", line, 1, 4,
            TestData.FileContentQuery(branch: branch, repository: _temporary.Repository))).WaitAsync(_timeout);

    [Fact]
    public void BlamesTheWorkingTreeOrTheBranch()
    {
        Assert.Equal(["blame", "--porcelain", "-L", "8,8", "--", "src/a.cs"], BlameProvider.BlameArguments("", "src/a.cs", 8));
        Assert.Equal(["blame", "--porcelain", "-L", "8,8", "origin/main", "--", "src/a.cs"], BlameProvider.BlameArguments("origin/main", "src/a.cs", 8));
    }

    [Fact]
    public async Task BlamesALineOfARepository()
    {
        _temporary.Commit("a.txt", "first\nsecond\n");
        // a line changed after the commit is not committed in the working tree
        File.WriteAllText(FilePath, "first\nchanged\n");

        var committed = await GetBlameAsync(1);
        var changed = await GetBlameAsync(2);

        Assert.NotNull(committed);
        Assert.True(committed.IsCommitted);
        Assert.Equal("Add a.txt", committed.Summary);
        Assert.Equal("Test", committed.Author);
        Assert.NotNull(changed);
        Assert.False(changed.IsCommitted);
    }

    [Fact]
    public async Task BlamesHeadForAFileGoneFromTheWorkingTree()
    {
        _temporary.Commit("a.txt", "first\n");
        // the preview shows the file of HEAD then, the blame is of the same version
        File.Delete(FilePath);

        var blame = await GetBlameAsync(1);

        Assert.NotNull(blame);
        Assert.True(blame.IsCommitted);
        Assert.Equal("Add a.txt", blame.Summary);
    }

    [Fact]
    public async Task GivesNoBlameForABranchLookingLikeAnOption()
    {
        _temporary.Commit("a.txt", "first\n");

        // git would take it as an option and blame the working tree
        Assert.Null(await GetBlameAsync(1, new Branch("--root")));
    }
}
