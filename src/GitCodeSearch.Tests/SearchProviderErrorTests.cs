using GitCodeSearch.Search.Provider;
using GitCodeSearch.Search.Result;
using GitCodeSearch.Utilities;
using System.Threading.Tasks;

namespace GitCodeSearch.Tests;

public class SearchProviderErrorTests
{
    private static FileContentSearchProvider CreateProvider() => new(TestData.FileContentQuery(branch: TestData.RemoteBranch));

    [Theory]
    [InlineData("fatal: unable to resolve revision: origin/main")]
    [InlineData("fatal: ambiguous argument 'origin/main': unknown revision")]
    [InlineData("fatal: bad revision 'origin/main'")]
    public void ReportsMissingBranch(string error)
    {
        var provider = CreateProvider();

        Assert.True(provider.TryParseErrorResult(error, out var errorResult));
        Assert.IsType<MissingBranchRepositorySearchResult>(errorResult);
    }

    [Fact]
    public async Task ReportsOutdatedGitInsteadOfMissingBranch()
    {
        var provider = CreateProvider();
        using var repository = new TemporaryGitRepository();
        string error = string.Empty;

        // the second "--end-of-options" is a revision for every git, as the first one is for an old git
        await foreach (var _ in TestData.Git.StreamLinesAsync(repository.Repository, ["grep", "-e", "text", "--end-of-options", "--end-of-options", "--", "*"], e => error = e))
        {
        }

        Assert.True(provider.TryParseErrorResult(error, out var errorResult));
        Assert.Equal(AbstractSearchProvider.OutdatedGitMessage, Assert.IsType<ErrorSearchResult>(errorResult).Error);
    }

    [Fact]
    public void IgnoresEmptyError()
    {
        var provider = CreateProvider();

        Assert.False(provider.TryParseErrorResult(string.Empty, out var errorResult));
        Assert.Null(errorResult);
    }

    [Fact]
    public void ReportsOtherErrorTrimmed()
    {
        var provider = CreateProvider();

        Assert.True(provider.TryParseErrorResult("fatal: not a git repository\n", out var errorResult));
        Assert.Equal("fatal: not a git repository", Assert.IsType<ErrorSearchResult>(errorResult).Error);
    }
}
