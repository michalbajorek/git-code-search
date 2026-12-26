using GitCodeSearch.Model;
using GitCodeSearch.Search;

namespace GitCodeSearch.Tests;

public class SearchOptionsTests
{
    [Fact]
    public void DefaultsAreThoseOfTheSettings()
    {
        Assert.Equal(new SearchOptions(), SearchOptions.From(new Settings()));
    }

    [Fact]
    public void OptionsAreThoseOfTheSettingsWhenTheSearchWasSetUp()
    {
        var branch = new Branch("origin/main");
        var settings = new Settings
        {
            SearchType = SearchType.CodeHistory,
            Pattern = "*.cs",
            Branch = branch,
            IsCaseSensitive = true,
            IsRegex = true,
            IsWholeWord = true,
            ShowInactiveRepositoriesInSearchResult = false,
            WarnOnMissingBranch = false,
        };

        var options = SearchOptions.From(settings);

        // a change after that is not used
        settings.SearchType = SearchType.CommitMessage;
        settings.Pattern = "*";
        settings.Branch = Branch.Empty;
        settings.IsCaseSensitive = settings.IsRegex = settings.IsWholeWord = false;
        settings.ShowInactiveRepositoriesInSearchResult = settings.WarnOnMissingBranch = true;

        Assert.Equal(
            new SearchOptions
            {
                SearchType = SearchType.CodeHistory,
                Pattern = new FilePatterns("*.cs"),
                Branch = branch,
                IsCaseSensitive = true,
                IsRegex = true,
                IsWholeWord = true,
                ShowInactiveRepositories = false,
                WarnOnMissingBranch = false,
            },
            options);
    }
}
