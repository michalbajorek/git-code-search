using GitCodeSearch.Model;
using GitCodeSearch.Search.Result;
using GitCodeSearch.ViewModels;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Tests;

public sealed class SearchControllerTests
{
    private readonly TestSettingsService _settings = new();

    private SearchController CreateController(int tabs)
    {
        var factory = TestSearchFactory.Create(_settings);
        var controller = new SearchController(_ => { }, factory, _settings.Current);

        for (int i = 0; i < tabs; i++)
            controller.Add(factory.Create($"search {i}", string.Empty, _ => { }));

        return controller;
    }

    private static List<string?> RecordPropertyChanges(SearchController controller)
    {
        List<string?> changes = [];
        ((INotifyPropertyChanged)controller).PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        return changes;
    }

    [Fact]
    public void ActivatingASnapshotUpdatesOnlyTheMatchingRepositoryAndSavesOnce()
    {
        using var repo = new TemporaryGitRepository();
        repo.Commit("a.txt", "foo");
        repo.Repository.Active = false;
        _settings.Current.Repositories = [repo.Repository];

        DispatcherTest.Run(async () =>
        {
            using var tab = TestSearchFactory.Create(_settings).Create("foo", "", _ => { });
            await tab.SearchAsync(CancellationToken.None);
            var row = Assert.IsType<InactiveRepositorySearchResult>(Assert.Single(tab.Results));
            Assert.NotSame(repo.Repository, row.Repository);

            var replacement = new Repository(repo.Path, false);
            var unrelated = new Repository(repo.RootDirectory, false);
            _settings.Current.Repositories = [replacement, unrelated];
            var activate = Assert.IsType<RelayCommand<InactiveRepositorySearchResult>>(tab.ActivateRepositoryCommand);
            await activate.ExecuteAsync(row);

            Assert.True(replacement.Active);
            Assert.False(unrelated.Active);
            Assert.False(repo.Repository.Active);
            Assert.Equal(1, _settings.Saves);
            Assert.IsType<FileContentSearchResult>(Assert.Single(tab.Results));
        });
    }

    [Fact]
    public void CurrentIsNullWithoutTabs()
    {
        var controller = CreateController(0);

        Assert.Equal(-1, controller.CurrentIndex);
        Assert.Null(controller.Current);
    }

    [Fact]
    public void ChangingTheIndexReportsTheCurrentTab()
    {
        // bound as the parameter of Ctrl+W, which closes the current tab
        var controller = CreateController(2);
        var changes = RecordPropertyChanges(controller);

        controller.CurrentIndex = 1;

        Assert.Contains(nameof(SearchController.Current), changes);
        Assert.Same(controller[1], controller.Current);
    }

    [Fact]
    public void RemovingATabReportsTheCurrentTab()
    {
        // the tab control keeps the index, another tab is current then
        var controller = CreateController(3);
        controller.CurrentIndex = 1;
        var changes = RecordPropertyChanges(controller);

        controller.RemoveAt(1);

        Assert.Contains(nameof(SearchController.Current), changes);
        Assert.Same(controller[1], controller.Current);
    }

    [Fact]
    public void ClosingATabStopsItsSearch()
    {
        var controller = CreateController(2);
        var closed = controller[0];
        var kept = controller[1];

        controller.Remove(closed);

        Assert.True(closed.ResultsToken.IsCancellationRequested);
        Assert.False(kept.ResultsToken.IsCancellationRequested);
    }

    [Fact]
    public void ClosingAllTabsStopsTheirSearches()
    {
        var controller = CreateController(2);
        var tabs = new List<SearchViewModel>(controller);

        controller.Clear();

        Assert.All(tabs, tab => Assert.True(tab.ResultsToken.IsCancellationRequested));
    }

    [Fact]
    public void ClosingOtherTabsKeepsTheSearchOfTheRemainingOne()
    {
        var controller = CreateController(3);
        var kept = controller[1];
        var others = new[] { controller[0], controller[2] };

        controller.RemoveAllExcept(kept);

        Assert.Same(kept, Assert.Single(controller));
        Assert.Equal(0, controller.CurrentIndex);
        Assert.False(kept.ResultsToken.IsCancellationRequested);
        Assert.All(others, tab => Assert.True(tab.ResultsToken.IsCancellationRequested));
    }

    [Theory]
    [InlineData(nameof(Settings.Branch))]
    [InlineData(nameof(Settings.SearchType))]
    [InlineData(nameof(Settings.Pattern))]
    [InlineData(nameof(Settings.IsCaseSensitive))]
    [InlineData(nameof(Settings.IsRegex))]
    [InlineData(nameof(Settings.IsWholeWord))]
    public void DifferentSearchOptionsKeepTheFirstTab(string option)
    {
        DispatcherTest.Run(async () =>
        {
            var controller = CreateController(0);
            controller.SearchText = "foo";
            var settings = _settings.Current;
            settings.Branch = new Branch("origin/main");
            await controller.SearchAsync(CancellationToken.None);
            var first = Assert.Single(controller);

            switch (option)
            {
                case nameof(Settings.Branch): settings.Branch = new Branch("origin/dev"); break;
                case nameof(Settings.SearchType): settings.SearchType = SearchType.CodeHistory; break;
                case nameof(Settings.Pattern): settings.Pattern = "*.cs"; break;
                case nameof(Settings.IsCaseSensitive): settings.IsCaseSensitive = true; break;
                case nameof(Settings.IsRegex): settings.IsRegex = true; break;
                case nameof(Settings.IsWholeWord): settings.IsWholeWord = true; break;
            }

            await controller.SearchAsync(CancellationToken.None);
            Assert.Equal(2, controller.Count);
            Assert.Same(first, controller[0]);
            Assert.Same(controller[1], controller.Current);
            Assert.NotEqual(first.TabDetails, controller[1].TabDetails);

            settings.Branch = new Branch(settings.Branch.ToString());
            await controller.SearchAsync(CancellationToken.None);
            Assert.Equal(2, controller.Count);
            Assert.Same(controller[1], controller.Current);
        });
    }

    [Fact]
    public async Task CancelledSearchFinishingAfterTabReuseKeepsTheNewSearchRunning()
    {
        using var tab = CreateController(1)[0];
        var first = new TaskCompletionSource();
        var second = new TaskCompletionSource();
        CancellationToken oldToken = default;
        var oldSearch = tab.RunSearchAsync(token =>
        {
            oldToken = token;
            return first.Task;
        }, CancellationToken.None);

        tab.Initialize("next", "");
        Assert.True(oldToken.IsCancellationRequested);
        var newSearch = tab.RunSearchAsync(_ => second.Task, CancellationToken.None);
        first.SetCanceled(oldToken);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => oldSearch);

        Assert.True(tab.Presentation.IsSearching);
        Assert.Contains("searching", tab.Presentation.Summary);
        second.SetResult();
        await newSearch;
        Assert.False(tab.Presentation.IsSearching);
    }

    [Fact]
    public void ConcurrentExpansionsReplaceEachInactiveRowOnlyOnce()
    {
        using var a = new TemporaryGitRepository();
        using var b = new TemporaryGitRepository();
        a.Commit("a.txt", "foo\nfoo\n");
        b.Commit("b.txt", "foo\n");
        a.Repository.Active = b.Repository.Active = false;
        _settings.Current.Repositories = [a.Repository, b.Repository];

        DispatcherTest.Run(async () =>
        {
            using var tab = TestSearchFactory.Create(_settings).Create("foo", "", _ => { });
            await tab.SearchAsync(CancellationToken.None);
            var first = Assert.IsType<InactiveRepositorySearchResult>(tab.Results[0]);
            var second = Assert.IsType<InactiveRepositorySearchResult>(tab.Results[1]);
            var command = Assert.IsType<RelayCommand<InactiveRepositorySearchResult>>(tab.SearchRepositoryCommand);

            // Both the search and activation actions can request the same row before git answers.
            await Task.WhenAll(command.ExecuteAsync(first), command.ExecuteAsync(second), command.ExecuteAsync(first));

            Assert.Equal([("a.txt", 1), ("a.txt", 2), ("b.txt", 1)], tab.Results.Select(result =>
            {
                var hit = Assert.IsType<FileContentSearchResult>(result);
                return (hit.Path, hit.Line);
            }));
        });
    }

    [Fact]
    public void MovingATabKeepsItsSearch()
    {
        var controller = CreateController(3);
        var moved = controller[0];

        controller.MoveTo(moved, controller[2]);

        Assert.Same(moved, controller[2]);
        Assert.Equal(2, controller.CurrentIndex);
        Assert.False(moved.ResultsToken.IsCancellationRequested);
    }
}
