using GitCodeSearch.Model;
using GitCodeSearch.Search;
using GitCodeSearch.Search.Result;
using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Data;

namespace GitCodeSearch.Tests;

/// <summary>
/// The view of the results as the list shows it. The view model reads the static <see cref="Settings.Current"/>, which these tests replace.
/// </summary>
[Collection(nameof(SettingsCollection))]
public sealed class ResultGroupingTests : IDisposable
{
    private readonly Settings _originalSettings = Settings.Current;
    private readonly FileContentSearchQuery _first = TestData.FileContentQuery(repository: new Repository(@"C:\first", true));
    private readonly FileContentSearchQuery _second = TestData.FileContentQuery(repository: new Repository(@"C:\second", true));
    private readonly FileContentSearchQuery _third = TestData.FileContentQuery(repository: new Repository(@"C:\third", true));

    public ResultGroupingTests() => Settings.Current = new Settings { GroupResults = true };

    public void Dispose() => Settings.Current = _originalSettings;

    private sealed class PreviewHost : IPreviewHost
    {
        public PreviewViewModel? FilePreview => null;
        public bool IsPreviewVisible => false;
        public void ShowPreview(PreviewViewModelBase? preview, bool reveal) { }
    }

    private static SearchViewModel Create() =>
        new("foo", string.Empty, _ => { }, new PreviewHost(), new RecordedMessages(), new RecordedLauncher(), new RepositoryHelper(new RecordedLauncher(), new RecordedMessages()));

    private static FileContentSearchResult Hit(FileContentSearchQuery query, string path, int line) => new("foo", path, line, 1, 3, query);

    private static CollectionView View(SearchViewModel search) => (CollectionView)CollectionViewSource.GetDefaultView(search.Results);

    /// <summary>
    /// "repository/file: lines" of every group, in the order of the list.
    /// </summary>
    private static string[] Groups(SearchViewModel search) =>
        [.. View(search).Groups.Cast<CollectionViewGroup>().SelectMany(repository => repository.Items.Cast<CollectionViewGroup>()
            .Select(file => $"{((Repository)repository.Name).Name}/{file.Name}: {string.Join(' ', file.Items.Cast<object>().Select(Line))}"))];

    private static string Line(object result) => result is FileContentSearchResult hit ? $"{hit.Line}" : "message";

    [Fact]
    public void ResultsAreGroupedInTheOrderTheyCome()
    {
        var search = Create();

        foreach (var hit in new[] { Hit(_second, "b", 9), Hit(_second, "b", 10), Hit(_second, "a", 1), Hit(_first, "c", 2) })
            search.Results.Add(hit);

        Assert.Equal(["second/b: 9 10", "second/a: 1", "first/c: 2"], Groups(search));
    }

    [Fact]
    public void ResultsOfAnInactiveRepositoryTakeThePlaceOfItsCount()
    {
        var search = Create();
        search.Results.Add(Hit(_first, "a", 1));
        search.Results.Add(new InactiveRepositorySearchResult(_second.Repository, 3));
        search.Results.Add(new InactiveRepositorySearchResult(_third.Repository, 1));

        // as SearchEngine.SearchRepositoryAsync does
        search.Results[1] = Hit(_second, "b", 1);
        search.Results.Insert(2, Hit(_second, "b", 2));
        search.Results.Insert(3, Hit(_second, "a", 5));

        Assert.Equal(["first/a: 1", "second/b: 1 2", "second/a: 5", "third/: message"], Groups(search));
    }

    [Fact]
    public void ResultsInsertedAnywhereAreInTheirPlace()
    {
        var search = Create();
        var random = new Random(1);

        // often at the same place, where the keys between two results run out
        for (int line = 0; line < 500; line++)
            search.Results.Insert(line % 3 == 0 ? 0 : random.Next(Math.Min(search.Results.Count, 5) + 1), Hit(_first, "a", line));

        Assert.Equal(search.Results.Select(Line), View(search).Cast<object>().Select(Line));
    }

    [Fact]
    public void EqualResultsAreKeptApart()
    {
        var search = Create();
        search.Results.Add(Hit(_first, "a", 1));
        search.Results.Add(Hit(_first, "b", 1));
        search.Results.Add(Hit(_first, "a", 1));

        Assert.Equal(["first/a: 1 1", "first/b: 1"], Groups(search));
    }

    [Fact]
    public void NextSearchOfTheTabStartsAnew()
    {
        var search = Create();
        search.Results.Add(Hit(_first, "a", 1));
        search.Results.Add(Hit(_second, "b", 1));

        search.Initialize("bar", string.Empty);
        search.Results.Add(Hit(_second, "b", 7));
        search.Results.Add(Hit(_first, "a", 8));
        search.Results.RemoveAt(0);
        search.Results.Add(Hit(_third, "c", 9));

        Assert.Equal(["first/a: 8", "third/c: 9"], Groups(search));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FilterEditsAndReplacementsKeepTheViewAndSummaryInSync(bool grouped)
    {
        using var search = Create();
        search.IsGrouped = grouped;
        search.ResultFilter = "alpha";
        await search.RunSearchAsync(_ =>
        {
            search.Results.Add(Hit(_first, "alpha", 1));
            search.Results.Add(Hit(_second, "beta", 2));
            return Task.CompletedTask;
        }, CancellationToken.None);
        Assert.StartsWith("1 of 2 results", search.Summary);
        Assert.Equal("1", Line(Assert.Single(View(search).Cast<object>())));
        search.ResultFilter = "beta";
        Assert.Equal("2", Line(Assert.Single(View(search).Cast<object>())));
        await search.RunSearchAsync(_ =>
        {
            search.Results[1] = Hit(_second, "gamma", 3);
            return Task.CompletedTask;
        }, CancellationToken.None);
        Assert.StartsWith("0 of 2 results", search.Summary);
        Assert.True(search.IsEmptyStateVisible);
        Assert.Empty(View(search).Cast<object>());
        search.Results.Insert(0, Hit(_third, "beta", 4));
        Assert.Equal("4", Line(Assert.Single(View(search).Cast<object>())));
        search.Results.RemoveAt(0);
        Assert.Empty(View(search).Cast<object>());
        search.ResultFilter = "";
        Assert.StartsWith("2 results", search.Summary);
        Assert.False(search.IsEmptyStateVisible);
        Assert.Equal(2, View(search).Count);
    }

    [Fact]
    public void FilterAndGroupingCanChangeWithResultsInTheList()
    {
        var search = Create();
        foreach (var hit in new[] { Hit(_second, "b", 9), Hit(_first, "a", 1), Hit(_first, "b", 2) })
            search.Results.Add(hit);

        search.IsGrouped = false;
        Assert.Null(View(search).Groups);
        Assert.Equal(["9", "1", "2"], View(search).Cast<object>().Select(Line));

        search.Results.Add(Hit(_first, "c", 3));
        search.IsGrouped = true;
        Assert.Equal(["second/b: 9", "first/a: 1", "first/b: 2", "first/c: 3"], Groups(search));

        string text = search.Results[0].ToString()!;
        search.ResultFilter = text;
        Assert.Equal(search.Results.Where(r => r.ToString()!.Contains(text, StringComparison.OrdinalIgnoreCase)), View(search).Cast<ISearchResult>());
    }

    /// <summary>
    /// Takes a fraction of a second; it took 12 and more when the place of every result was looked up from the start of the list.
    /// </summary>
    [Fact]
    public void ManyResultsAreGroupedQuickly()
    {
        var search = Create();
        List<ISearchResult> results = [.. Enumerable.Range(0, 40_000).Select(i => Hit(_first, $"file {i / 20}", i))];

        var stopwatch = Stopwatch.StartNew();
        foreach (var result in results)
            search.Results.Add(result);

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(8), $"took {stopwatch.Elapsed}");
        Assert.True(results.SequenceEqual(View(search).Cast<ISearchResult>(), ReferenceEqualityComparer.Instance));
    }
}
