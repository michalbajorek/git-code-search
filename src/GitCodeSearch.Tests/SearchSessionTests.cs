using GitCodeSearch.Model;
using GitCodeSearch.Search;
using GitCodeSearch.Search.Result;
using System;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Tests;

public class SearchSessionTests
{
    [Fact]
    public async Task ChangingSettingsDoesNotChangeThePreparedSearch()
    {
        using var repo = new TemporaryGitRepository();
        repo.Commit("a.txt", "foo");
        var configured = new Repository(repo.Path, true);
        var settings = new Settings { Repositories = [configured], Pattern = "*.txt" };
        ObservableCollection<ISearchResult> results = [];
        using var session = new SearchSession("foo", "", settings, results, _ => { }, TestData.Git);

        configured.Path = repo.RootDirectory;
        configured.Active = false;
        settings.Repositories.Clear();
        settings.Pattern = "*.cs";
        settings.SearchType = SearchType.CommitMessage;
        await session.SearchAsync(CancellationToken.None).WaitAsync(TestData.GitTimeout);

        var hit = Assert.IsType<FileContentSearchResult>(Assert.Single(results));
        Assert.Equal(repo.Path, hit.Query.Repository.Path);
        Assert.Equal("*.txt", hit.Query.Pattern.ToString());
    }

    [Fact]
    public async Task ResultHeadersFollowRepositoryStatusUntilTheSessionCloses()
    {
        using var repo = new TemporaryGitRepository();
        repo.Commit("a.txt", "foo");
        var settings = new Settings { Repositories = [repo.Repository] };
        var original = new RepositoryStatus("main", null, 0, 0, 0, 0, null);
        repo.Repository.Status = original;
        ObservableCollection<ISearchResult> results = [];
        using var session = new SearchSession("foo", "", settings, results, _ => { }, TestData.Git);
        await session.SearchAsync(CancellationToken.None).WaitAsync(TestData.GitTimeout);
        var snapshot = Assert.IsType<FileContentSearchResult>(Assert.Single(results)).Query.Repository;
        Assert.Same(original, snapshot.Status);

        var changed = original with { Changes = 1 };
        repo.Repository.Status = changed;
        Assert.Same(changed, snapshot.Status);
        session.Dispose();
        repo.Repository.Status = original;
        Assert.Same(changed, snapshot.Status);
    }

    [Fact]
    public async Task DisposingASessionCancelsWorkAndPreventsRestart()
    {
        using var session = new SearchSession("foo", "", new Settings(), [], _ => { }, TestData.Git);
        var running = session.RunAsync(token => Task.Delay(Timeout.Infinite, token), CancellationToken.None);
        Assert.True(session.IsSearching);

        session.Dispose();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(TestData.GitTimeout));
        Assert.False(session.IsSearching);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.SearchAsync(CancellationToken.None));
    }
}
