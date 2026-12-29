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
/// Searches temporary repositories with the real git.
/// </summary>
public sealed class SearchEngineTests : IDisposable
{
    private static readonly TimeSpan _timeout = TestData.GitTimeout;

    private readonly List<TemporaryGitRepository> _temporaries = [];
    private readonly ObservableCollection<ISearchResult> _results = [];
    private readonly List<Repository> _repositories = [];
    private readonly List<Repository?> _progress = [];
    private SearchOptions _options = new();

    public void Dispose()
    {
        foreach (var temporary in _temporaries)
            temporary.Dispose();
    }

    /// <summary>
    /// Adds a repository to search, with a commit of "a.txt".
    /// </summary>
    private Repository AddRepository(string content, bool active = true)
    {
        var temporary = new TemporaryGitRepository();
        _temporaries.Add(temporary);
        temporary.Commit("a.txt", content);
        temporary.Repository.Active = active;
        _repositories.Add(temporary.Repository);
        return temporary.Repository;
    }

    private SearchEngine CreateEngine(string search = "foo", string author = "", Action<Repository?>? onRepositorySearch = null) =>
        new(search, author, _options, _repositories, _results, onRepositorySearch ?? _progress.Add, TestData.Git);

    private static Task SearchAsync(SearchEngine engine, CancellationToken cancellationToken = default) =>
        engine.SearchAsync(cancellationToken).WaitAsync(_timeout);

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

        Assert.Equal([(first, 1), (first, 3), (second, 2)], _results.Select(Hit));
    }

    [Fact]
    public async Task InactiveRepositoryComesLastWithTheCountOnly()
    {
        var inactive = AddRepository("foo\nbar\nfoo\n", active: false);
        var active = AddRepository("foo\n");

        await SearchAsync(CreateEngine());

        Assert.Equal(2, _results.Count);
        Assert.Equal((active, 1), Hit(_results[0]));
        Assert.Equal(new InactiveRepositorySearchResult(inactive, 2), _results[1]);
    }

    [Fact]
    public async Task InactiveRepositoryWithoutMatchesIsNotShown()
    {
        AddRepository("bar\n", active: false);

        await SearchAsync(CreateEngine());

        Assert.Empty(_results);
    }

    [Fact]
    public async Task InactiveRepositoriesAreNotSearchedWhenTheyAreHidden()
    {
        AddRepository("foo\n", active: false);
        _options = _options with { ShowInactiveRepositories = false };

        await SearchAsync(CreateEngine());

        Assert.Empty(_results);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReportsEveryRepositoryAndTheEnd(bool showInactive)
    {
        // the progress bar counts all repositories, the skipped ones too
        var inactive = AddRepository("foo\n", active: false);
        var active = AddRepository("foo\n");
        _options = _options with { ShowInactiveRepositories = showInactive };

        await SearchAsync(CreateEngine());

        Assert.Equal([active, inactive, null], _progress);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RepositoryWhoseFolderIsGoneDoesNotStopTheSearch(bool active)
    {
        var gone = new Repository(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), active);
        _repositories.Add(gone);
        var found = AddRepository("foo\n");
        var inactive = AddRepository("foo\n", active: false);

        await SearchAsync(CreateEngine());

        // a repository which is not searched anyway is not worth a message
        Assert.Equal(active ? 3 : 2, _results.Count);
        Assert.Equal((found, 1), Hit(_results[0]));
        if (active)
            Assert.Same(gone, Assert.IsType<ErrorSearchResult>(_results[1]).Query.Repository);
        Assert.Equal(new InactiveRepositorySearchResult(inactive, 1), _results[^1]);
        Assert.Equal([found, gone, inactive, null], _progress);
    }

    [Fact]
    public async Task ManyRepositoriesKeepTheirOrder()
    {
        // more than are searched at once; the first one takes the longest
        var repositories = Enumerable.Range(0, 10).Select(i => AddRepository(string.Concat(Enumerable.Repeat("foo\n", i == 0 ? 5_000 : 1)))).ToList();

        await SearchAsync(CreateEngine());

        Assert.Equal(5_009, _results.Count);
        Assert.Equal(repositories, _results.Select(r => Hit(r).Repository).Distinct());
        Assert.Equal([.. repositories, null], _progress);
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
        _options = _options with { SearchType = Enum.Parse<SearchType>(searchType) };

        await SearchAsync(CreateEngine(search, author));

        Assert.Equal(2, _results.Count);
        Assert.IsType(resultType, _results[0]);
        Assert.Equal(new InactiveRepositorySearchResult(inactive, 1), _results[1]);
    }

    [Theory]
    [InlineData(nameof(SearchType.CommitMessage))]
    [InlineData(nameof(SearchType.CodeHistory))]
    public async Task CommitsOfOtherAuthorsAreNotFound(string searchType)
    {
        AddRepository("foo\n");
        _options = _options with { SearchType = Enum.Parse<SearchType>(searchType) };

        await SearchAsync(CreateEngine(searchType == nameof(SearchType.CommitMessage) ? "Add" : "foo", "Somebody"));

        Assert.Empty(_results);
    }

    [Theory]
    [InlineData("foo", false, false, false, new[] { 1, 2, 3 })]
    [InlineData("foo", true, false, false, new[] { 1, 3 })]
    [InlineData("foo", false, false, true, new[] { 1, 2 })]
    [InlineData("^fo+b", false, true, false, new[] { 3 })]
    [InlineData("^fo+b", false, false, false, new int[0])]
    public async Task OptionsAreUsed(string search, bool caseSensitive, bool regex, bool wholeWord, int[] lines)
    {
        AddRepository("foo\nFOO\nfoobar\n");
        _options = _options with { IsCaseSensitive = caseSensitive, IsRegex = regex, IsWholeWord = wholeWord };

        await SearchAsync(CreateEngine(search));

        Assert.Equal(lines, _results.Select(r => Hit(r).Line));
    }

    [Fact]
    public async Task OnlyFilesOfThePatternAreSearched()
    {
        AddRepository("foo\n");
        _temporaries[0].Commit("b.cs", "foo\n");
        _options = _options with { Pattern = new FilePatterns("*.cs") };

        await SearchAsync(CreateEngine());

        Assert.Equal("b.cs", Assert.IsType<FileContentSearchResult>(Assert.Single(_results)).Path);
    }

    #endregion

    #region Errors

    [Fact]
    public async Task RepositoryWithoutTheBranchIsReportedAndTheOthersAreSearched()
    {
        var without = AddRepository("foo\n");
        var with = AddRepository("foo\n");
        var inactive = AddRepository("foo\n", active: false);
        _temporaries[1].RunGit("branch", "feature");
        _options = _options with { Branch = new Branch("feature") };

        await SearchAsync(CreateEngine());

        Assert.Equal(3, _results.Count);
        Assert.Same(without, Assert.IsType<MissingBranchRepositorySearchResult>(_results[0]).Query.Repository);
        Assert.Equal((with, 1), Hit(_results[1]));
        Assert.Same(inactive, Assert.IsType<MissingBranchRepositorySearchResult>(_results[2]).Query.Repository);
    }

    [Fact]
    public async Task MissingCommitBranchNamedLikeAFileIsReportedForSearchAndCount()
    {
        var active = AddRepository("foo\n");
        var inactive = AddRepository("foo\n", active: false);
        _options = _options with { SearchType = SearchType.CommitMessage, Branch = new Branch("a.txt") };

        await SearchAsync(CreateEngine("Add"));

        Assert.Equal([active, inactive], _results.Select(r => Assert.IsType<MissingBranchRepositorySearchResult>(r).Query.Repository));
    }

    [Fact]
    public async Task MissingBranchIsNotReportedWhenItsWarningIsOff()
    {
        AddRepository("foo\n");
        AddRepository("foo\n", active: false);
        _options = _options with { Branch = new Branch("feature") };
        _options = _options with { WarnOnMissingBranch = false };

        await SearchAsync(CreateEngine());

        Assert.Empty(_results);
    }

    [Fact]
    public async Task ErrorOfGitIsAResultOfEachRepository()
    {
        var active = AddRepository("foo\n");
        var inactive = AddRepository("foo\n", active: false);
        _options = _options with { IsRegex = true };

        await SearchAsync(CreateEngine("("));

        Assert.Equal([active, inactive], _results.Select(r => Assert.IsType<ErrorSearchResult>(r).Query.Repository));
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
            _progress.Add(repository);
            if (repository == second)
                cts.Cancel();
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SearchAsync(engine, cts.Token));

        Assert.Equal((first, 1), Hit(Assert.Single(_results)));
        Assert.Equal([first, second], _progress);
    }

    [Fact]
    public async Task NoResultComesAfterTheCancellation()
    {
        AddRepository(string.Concat(Enumerable.Repeat("foo\n", 5_000)));
        using var cts = new CancellationTokenSource();
        _results.CollectionChanged += (_, _) =>
        {
            if (_results.Count == 3)
                cts.Cancel();
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SearchAsync(CreateEngine(), cts.Token));

        Assert.Equal(3, _results.Count);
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

        await engine.SearchRepositoryAsync(inactive, 1, CancellationToken.None).WaitAsync(_timeout);

        Assert.Equal([(before, 1), (inactive, 1), (inactive, 3), (inactive, 4)], _results.Take(4).Select(Hit));
        Assert.Equal(new InactiveRepositorySearchResult(after, 1), Assert.Single(_results.Skip(4)));
    }

    [Fact]
    public async Task ExpandingAnInactiveRepositoryAfterItsLastMatchDisappearsRemovesOnlyItsCount()
    {
        var before = AddRepository("foo\n");
        var inactive = AddRepository("foo\n", active: false);
        var after = AddRepository("foo\n", active: false);
        var engine = CreateEngine();
        await SearchAsync(engine);
        File.WriteAllText(Path.Combine(inactive.Path, "a.txt"), "bar\n");

        await engine.SearchRepositoryAsync(inactive, 1, CancellationToken.None).WaitAsync(_timeout);

        Assert.Equal(2, _results.Count);
        Assert.Equal((before, 1), Hit(_results[0]));
        Assert.Equal(new InactiveRepositorySearchResult(after, 1), _results[1]);
    }

    [Fact]
    public async Task CancelledSearchOfAnInactiveRepositoryKeepsItsCount()
    {
        var inactive = AddRepository("foo\n", active: false);
        var engine = CreateEngine();
        await SearchAsync(engine);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => engine.SearchRepositoryAsync(inactive, 0, new CancellationToken(canceled: true)).WaitAsync(_timeout));

        Assert.Equal(new InactiveRepositorySearchResult(inactive, 1), Assert.Single(_results));
    }

    #endregion
}
