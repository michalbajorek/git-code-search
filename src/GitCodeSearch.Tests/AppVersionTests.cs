using GitCodeSearch.Utilities;

namespace GitCodeSearch.Tests;

public class AppVersionTests
{
    [Theory]
    [InlineData("1.2.0+1a6e77f0123456789abcdef0123456789abcdef0", "1.2.0 (1a6e77f)")]
    [InlineData("1.2.0-beta.1+1a6e77f0123", "1.2.0-beta.1 (1a6e77f)")]
    [InlineData("1.2.0", "1.2.0")]
    [InlineData("1.2.0+abc", "1.2.0 (abc)")]
    [InlineData("", "unknown")]
    [InlineData(null, "unknown")]
    public void ShowsTheVersionAndTheShortCommit(string? informationalVersion, string expected)
    {
        Assert.Equal(expected, AppVersion.Format(informationalVersion));
    }

    [Fact]
    public void BuildHasAVersion()
    {
        // "unknown" when the project stops generating it
        Assert.Matches(@"^\d+\.\d+\.\d+", AppVersion.Current);
    }
}
