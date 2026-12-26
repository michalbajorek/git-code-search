using GitCodeSearch.Search;
using GitCodeSearch.Search.Provider;
using System.Linq;

namespace GitCodeSearch.Tests;

public class FilePatternsTests
{
    [Theory]
    [InlineData("*.cs;*.xaml")]
    [InlineData("*.cs; *.xaml")]
    [InlineData(" *.cs ;  *.xaml ")]
    [InlineData("*.cs;;*.xaml;")]
    public void SpacesAndEmptyPatternsAreLeftOut(string pattern)
    {
        Assert.Equal(["*.cs", "*.xaml"], new FilePatterns(pattern));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(";")]
    [InlineData(null)]
    public void NoPatternGivesNoPathspec(string? pattern)
    {
        Assert.Empty(new FilePatterns(pattern));
    }

    [Fact]
    public void SamePatternsAreEqualAndHaveTheSameHashCode()
    {
        var patterns = new FilePatterns("*.cs;*.xaml");
        var same = new FilePatterns(" *.cs ; *.xaml;");

        Assert.True(patterns.Equals(same));
        Assert.True(patterns.Equals((object)same));
        Assert.Equal(patterns.GetHashCode(), same.GetHashCode());
    }

    [Theory]
    [InlineData("*.cs")]
    [InlineData("*.xaml;*.cs")]
    [InlineData("*.CS;*.xaml")]
    [InlineData("")]
    public void DifferentPatternsAreNotEqual(string pattern)
    {
        Assert.False(new FilePatterns("*.cs;*.xaml").Equals(new FilePatterns(pattern)));
    }

    [Fact]
    public void QueriesWithTheSamePatternsHaveTheSameHashCode()
    {
        var query = TestData.FileContentQuery(pattern: "*.cs;*.xaml");
        var same = query with { Pattern = new FilePatterns("*.cs; *.xaml") };

        Assert.Equal(query, same);
        Assert.Equal(query.GetHashCode(), same.GetHashCode());
    }

    [Fact]
    public void FileContentSearchWithoutPatternSearchesAllFiles()
    {
        var provider = new FileContentSearchProvider(TestData.FileContentQuery(pattern: ""));

        Assert.Equal("--", provider.GetArguments().Last());
    }

    [Fact]
    public void CodeHistorySearchTrimsPatterns()
    {
        var provider = new CodeHistorySearchProvider(TestData.CodeHistoryQuery(pattern: "*.cs; *.xaml;"));

        Assert.Equal(["--", "*.cs", "*.xaml"], provider.GetArguments().TakeLast(3));
    }
}
