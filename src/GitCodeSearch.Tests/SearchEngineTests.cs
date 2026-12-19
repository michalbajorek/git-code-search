using GitCodeSearch.Model;
using GitCodeSearch.Search;
using GitCodeSearch.Search.Result;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Tests;

/// <summary>
/// Searches temporary repositories with the real git. The engine reads the static <see cref="Settings.Current"/>, which these tests replace.
/// </summary>
[Collection(nameof(SettingsCollection))]
public sealed class SearchEngineTests : IDisposable
{
    private static readonly TimeSpan Timeout = TestData.GitTimeout;

    private readonly Settings originalSettings_ = Settings.Current;
    private readonly List<TemporaryGitRepository> temporaries_ = [];
    private readonly ObservableCollection<ISearchResult> results_ = [];
    private readonly List<Repository?> progress_ = [];

    public SearchEngineTests() => Settings.Current = new Settings();

    public void Dispose()
    {
        Settings.Current = originalSettings_;
        foreach (var temporary in temporaries_)
            temporary.Dispose();
    }

    /// <summary>
    /// Adds a repository to the settings, with a commit of "a.txt".
    /// </summary>
    private Repository AddRepository(string content, bool active = true)
    {
        var temporary = new TemporaryGitRepository();
        temporaries_.Add(temporary);
        temporary.Commit("a.txt", content);
        temporary.Repository.Active = active;
        Settings.Current.Repositories.Add(temporary.Repository);
        return temporary.Repository;
    }

    private SearchEngine CreateEngine(string search = "foo", string author = "", Action<Repository?>? onRepositorySearch = null) =>
        new(search, author, results_, onRepositorySearch ?? progress_.Add);

    private static Task SearchAsync(SearchEngine engine, CancellationToken cancellationToken = default) =>
        engine.SearchAsync(cancellationToken).WaitAsync(Timeout);

    private static (Repository Repository, int Line) Hit(ISearchResult result)
    {
        var hit = Assert.IsType<FileContentSearchResult>(result);
        return (hit.Query.Repository, hit.Line);
    }

    #region Repositories

    [Fact]
    public async Task FindsTheLinesOfAllActiveRepositoriesInOrder()
    {
        var first = AddRepository("foo\nbar\nfoo\n");
        var second = AddRepository("bar\nfoo\n");

        await SearchAsync(CreateEngine());

        Assert.Equal([(first, 1), (first, 3), (second, 2)], results_.Select(Hit));
    }

    [Fact]
    public async Task InactiveRepositoryComesLastWithTheCountOnly()
    {
        var inactive = AddRepository("foo\nbar\nfoo\n", active: false);
        var active = AddRepository("foo\n");

        await SearchAsync(CreateEngine());

        Assert.Equal(2, results_.Count);
        Assert.Equal((active, 1), Hit(results_[0]));
        Assert.Equal(new InactiveRepositorySearchResult(inactive, 2), results_[1]);
    }

    [Fact]
    public async Task InactiveRepositoryWithoutMatchesIsNotShown()
    {
        AddRepository("bar\n", active: false);

        await SearchAsync(CreateEngine());

        Assert.Empty(results_);
    }

    [Fact]
    public async Task InactiveRepositoriesAreNotSearchedWhenTheyAreHidden()
    {
        AddRepository("foo\n", active: false);
        Settings.Current.ShowInactiveRepositoriesInSearchResult = false;

        await SearchAsync(CreateEngine());

        Assert.Empty(results_);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReportsEveryRepositoryAndTheEnd(bool showInactive)
    {
        // the progress bar counts all repositories, the skipped ones too
        var inactive = AddRepository("foo\n", active: false);
        var active = AddRepository("foo\n");
        Settings.Current.ShowInactiveRepositoriesInSearchResult = showInactive;

        await SearchAsync(CreateEngine());

        Assert.Equal([active, inactive, null], progress_);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RepositoryWhoseFolderIsGoneDoesNotStopTheSearch(bool active)
    {
        var gone = new Repository(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), active);
        Settings.Current.Repositories.Add(gone);
        var found = AddRepository("foo\n");
        var inactive = AddRepository("foo\n", active: false);

        await SearchAsync(CreateEngine());

        // a repository which is not searched anyway is not worth a message
        Assert.Equal(active ? 3 : 2, results_.Count);
        Assert.Equal((found, 1), Hit(results_[0]));
        if (active)
            Assert.Same(gone, Assert.IsType<ErrorSearchResult>(results_[1]).Query.Repository);
        Assert.Equal(new InactiveRepositorySearchResult(inactive, 1), results_[^1]);
        Assert.Equal([found, gone, inactive, null], progress_);
    }

    [Fact]
    public async Task ManyRepositoriesKeepTheirOrder()
    {
        // more than are searched at once; the first one takes the longest
        var repositories = Enumerable.Range(0, 10).Select(i => AddRepository(string.Concat(Enumerable.Repeat("foo\n", i == 0 ? 5_000 : 1)))).ToList();

        await SearchAsync(CreateEngine());

        Assert.Equal(5_009, results_.Count);
        Assert.Equal(repositories, results_.Select(r => Hit(r).Repository).Distinct());
        Assert.Equal([.. repositories, null], progress_);
    }

    #endregion

    #region Options

    [Theory]
    [InlineData(nameof(SearchType.FileContent), "foo", "", typeof(FileContentSearchResult))]
    [InlineData(nameof(SearchType.CommitMessage), "Add a", "", typeof(CommitMessageSearchResult))]
    [InlineData(nameof(SearchType.CommitMessage), "", "Test", typeof(CommitMessageSearchResult))]
    [InlineData(nameof(SearchType.CodeHistory), "foo", "Test", typeof(CodeHistorySearchResult))]
    public async Task SearchTypeDecidesWhatIsFound(string searchType, string search, string author, Type resultType)
    {
        AddRepository("foo\n");
        var inactive = AddRepository("foo\n", active: false);
        Settings.Current.SearchType = Enum.Parse<SearchType>(searchType);

        await SearchAsync(CreateEngine(search, author));

        Assert.Equal(2, results_.Count);
        Assert.IsType(resultType, results_[0]);
        Assert.Equal(new InactiveRepositorySearchResult(inactive, 1), results_[1]);
    }

    [Theory]
    [InlineData(nameof(SearchType.CommitMessage))]
    [InlineData(nameof(SearchType.CodeHistory))]
    public async Task CommitsOfOtherAuthorsAreNotFound(string searchType)
    {
        AddRepository("foo\n");
        Settings.Current.SearchType = Enum.Parse<SearchType>(searchType);

        await SearchAsync(CreateEngine(searchType == nameof(SearchType.CommitMessage) ? "Add" : "foo", "Somebody"));

        Assert.Empty(results_);
    }

    [Theory]
    [InlineData("foo", false, false, false, new[] { 1, 2, 3 })]
    [InlineData("foo", true, false, false, new[] { 1, 3 })]
    [InlineData("foo", false, false, true, new[] { 1, 2 })]
    [InlineData("^fo+b", false, true, false, new[] { 3 })]
    [InlineData("^fo+b", false, false, false, new int[0])]
    public async Task OptionsOfTheSettingsAreUsed(string search, bool caseSensitive, bool regex, bool wholeWord, int[] lines)
    {
        AddRepository("foo\nFOO\nfoobar\n");
        Settings.Current.IsCaseSensitive = caseSensitive;
        Settings.Current.IsRegex = regex;
        Settings.Current.IsWholeWord = wholeWord;

        await SearchAsync(CreateEngine(search));

        Assert.Equal(lines, results_.Select(r => Hit(r).Line));
    }

    [Fact]
    public async Task OnlyFilesOfThePatternAreSearched()
    {
        AddRepository("foo\n");
        temporaries_[0].Commit("b.cs", "foo\n");
        Settings.Current.Pattern = "*.cs";

        await SearchAsync(CreateEngine());

        Assert.Equal("b.cs", Assert.IsType<FileContentSearchResult>(Assert.Single(results_)).Path);
    }

    [Fact]
    public async Task OptionsChangedAfterTheSearchWasSetUpAreNotUsed()
    {
        // a tab searches an inactive repository later with the options its other results were found with
        AddRepository("foo\nFOO\n");
        Settings.Current.IsCaseSensitive = true;
        var engine = CreateEngine();

        Settings.Current.IsCaseSensitive = false;
        Settings.Current.Pattern = "*.cs";
        Settings.Current.SearchType = SearchType.CommitMessage;
        Settings.Current.Branch = new Branch("missing");
        await SearchAsync(engine);

        Assert.Equal(1, Hit(Assert.Single(results_)).Line);
    }

    #endregion

    #region Errors

    [Fact]
    public async Task RepositoryWithoutTheBranchIsReportedAndTheOthersAreSearched()
    {
        var without = AddRepository("foo\n");
        var with = AddRepository("foo\n");
        var inactive = AddRepository("foo\n", active: false);
        temporaries_[1].RunGit("branch", "feature");
        Settings.Current.Branch = new Branch("feature");

        await SearchAsync(CreateEngine());

        Assert.Equal(3, results_.Count);
        Assert.Same(without, Assert.IsType<MissingBranchRepositorySearchResult>(results_[0]).Query.Repository);
        Assert.Equal((with, 1), Hit(results_[1]));
        Assert.Same(inactive, Assert.IsType<MissingBranchRepositorySearchResult>(results_[2]).Query.Repository);
    }

    [Fact]
    public async Task MissingBranchIsNotReportedWhenItsWarningIsOff()
    {
        AddRepository("foo\n");
        AddRepository("foo\n", active: false);
        Settings.Current.Branch = new Branch("feature");
        Settings.Current.WarnOnMissingBranch = false;

        await SearchAsync(CreateEngine());

        Assert.Empty(results_);
    }

    [Fact]
    public async Task ErrorOfGitIsAResultOfEachRepository()
    {
        var active = AddRepository("foo\n");
        var inactive = AddRepository("foo\n", active: false);
        Settings.Current.IsRegex = true;

        await SearchAsync(CreateEngine("("));

        Assert.Equal([active, inactive], results_.Select(r => Assert.IsType<ErrorSearchResult>(r).Query.Repository));
    }

    #endregion

    #region Cancellation

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancelledSearchKeepsItsResultsAndSearchesNoOtherRepository(bool active)
    {
        var first = AddRepository("foo\n");
        var second = AddRepository("foo\n", active);
        AddRepository("foo\n", active);
        using var cts = new CancellationTokenSource();
        var engine = CreateEngine(onRepositorySearch: repository =>
        {
            progress_.Add(repository);
            if (repository == second)
                cts.Cancel();
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SearchAsync(engine, cts.Token));

        Assert.Equal((first, 1), Hit(Assert.Single(results_)));
        Assert.Equal([first, second], progress_);
    }

    [Fact]
    public async Task NoResultComesAfterTheCancellation()
    {
        AddRepository(string.Concat(Enumerable.Repeat("foo\n", 5_000)));
        using var cts = new CancellationTokenSource();
        results_.CollectionChanged += (_, _) =>
        {
            if (results_.Count == 3)
                cts.Cancel();
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SearchAsync(CreateEngine(), cts.Token));

        Assert.Equal(3, results_.Count);
    }

    #endregion

    #region Search of an inactive repository

    [Fact]
    public async Task ResultsOfAnInactiveRepositoryReplaceItsCount()
    {
        var before = AddRepository("foo\n");
        var inactive = AddRepository("foo\nbar\nfoo\nfoo\n", active: false);
        var after = AddRepository("foo\n", active: false);
        var engine = CreateEngine();
        await SearchAsync(engine);

        await engine.SearchRepositoryAsync(inactive, 1, CancellationToken.None).WaitAsync(Timeout);

        Assert.Equal([(before, 1), (inactive, 1), (inactive, 3), (inactive, 4)], results_.Take(4).Select(Hit));
        Assert.Equal(new InactiveRepositorySearchResult(after, 1), Assert.Single(results_.Skip(4)));
    }

    [Fact]
    public async Task CancelledSearchOfAnInactiveRepositoryKeepsItsCount()
    {
        var inactive = AddRepository("foo\n", active: false);
        var engine = CreateEngine();
        await SearchAsync(engine);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => engine.SearchRepositoryAsync(inactive, 0, new CancellationToken(canceled: true)).WaitAsync(Timeout));

        Assert.Equal(new InactiveRepositorySearchResult(inactive, 1), Assert.Single(results_));
    }

    #endregion
}
