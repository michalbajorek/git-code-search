using GitCodeSearch.Model;

namespace GitCodeSearch.Search;

/// <summary>
/// What a search uses of the settings, as they were when it was set up: a change of the settings while it runs,
/// or before a repository of its results is searched later, does not mix two searches.
/// </summary>
internal sealed record SearchOptions
{
    public SearchType SearchType { get; init; }
    public FilePatterns Pattern { get; init; } = new("*");
    public Branch Branch { get; init; } = Branch.Empty;
    public bool IsCaseSensitive { get; init; }
    public bool IsRegex { get; init; }
    public bool IsWholeWord { get; init; }

    /// <summary>
    /// Whether the matches of the inactive repositories are counted.
    /// </summary>
    public bool ShowInactiveRepositories { get; init; } = true;

    /// <summary>
    /// Whether a repository without the branch is reported.
    /// </summary>
    public bool WarnOnMissingBranch { get; init; } = true;

    public static SearchOptions From(Settings settings) => new()
    {
        SearchType = settings.SearchType,
        Pattern = new FilePatterns(settings.Pattern),
        Branch = settings.Branch,
        IsCaseSensitive = settings.IsCaseSensitive,
        IsRegex = settings.IsRegex,
        IsWholeWord = settings.IsWholeWord,
        ShowInactiveRepositories = settings.ShowInactiveRepositoriesInSearchResult,
        WarnOnMissingBranch = settings.WarnOnMissingBranch,
    };
}
