using GitCodeSearch.Model;
using GitCodeSearch.Services;
using GitCodeSearch.Services.Implementations;
using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Tests;

/// <summary>
/// Fetches with the real git from remotes in temporary directories.
/// </summary>
public sealed class FetchTests : IDisposable
{
    private static readonly TimeSpan _timeout = TestData.GitTimeout;

    private readonly IRepositoryFetcher _fetcher;
    private readonly TemporaryGitRepository _origin = new();
    private readonly TemporaryGitRepository _failing = new();
    private readonly TemporaryGitRepository _working = new();

    public FetchTests()
    {
        var serviceProvider = new ServiceCollection()
            .AddGitCodeSearchServices()
            .BuildServiceProvider();

        _fetcher = serviceProvider.GetRequiredService<IRepositoryFetcher>();

        _origin.Commit("a.txt", "a\n");
        _failing.RunGit("remote", "add", "origin", Path.Combine(_origin.RootDirectory, "missing"));
        _working.RunGit("remote", "add", "origin", _origin.Path);
    }

    public void Dispose()
    {
        _origin.Dispose();
        _failing.Dispose();
        _working.Dispose();
    }

    [Fact]
    public async Task FailedFetchIsKeptAndTheNextRepositoryIsFetched()
    {
        Repository[] repositories = [_failing.Repository, _working.Repository];

        await _fetcher.FetchAllAsync(repositories, _ => { }).WaitAsync(_timeout);

        Assert.NotNull(_failing.Repository.FetchError);
        Assert.Null(_working.Repository.FetchError);
    }

    [Fact]
    public async Task GitWhichCannotBeStartedIsAnErrorOfTheFetch()
    {
        // git does not start in a folder which is gone
        var gone = new Repository(Path.Combine(_origin.RootDirectory, "gone"), true);

        string? error = await _fetcher.FetchAsync(gone).WaitAsync(_timeout);

        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public async Task SuccessfulFetchClearsThePreviousError()
    {
        _working.Repository.FetchError = "an earlier failure";

        await _fetcher.FetchAllAsync([_working.Repository], _ => { }).WaitAsync(_timeout);

        Assert.Null(_working.Repository.FetchError);
    }

    [Fact]
    public async Task FetchTakingTooLongIsStoppedAndTheNextRepositoryIsFetched()
    {
        // ssh which waits as for a passphrase nobody types; the arguments git adds end in the comment
        _failing.RunGit("remote", "set-url", "origin", "ssh://example.invalid/repo.git");
        _failing.RunGit("config", "core.sshCommand", "sleep 20 #");
        Repository[] repositories = [_failing.Repository, _working.Repository];

        var stopwatch = Stopwatch.StartNew();
        await _fetcher.FetchAllAsync(repositories, _ => { }, interactive: false, TimeSpan.FromSeconds(1)).WaitAsync(_timeout);

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(15), $"took {stopwatch.Elapsed}");
        Assert.Contains("took longer than 1 s", _failing.Repository.FetchError);
        Assert.Null(_working.Repository.FetchError);
    }

    [Fact]
    public async Task CancelledFetchStopsWithoutAnError()
    {
        _failing.RunGit("remote", "set-url", "origin", "ssh://example.invalid/repo.git");
        _failing.RunGit("config", "core.sshCommand", "sleep 20 #");
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(1));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _fetcher.FetchAllAsync([_failing.Repository], _ => { }, interactive: false, TimeSpan.FromMinutes(5), cts.Token).WaitAsync(_timeout));

        Assert.Null(_failing.Repository.FetchError);
    }

    [Fact]
    public async Task BackgroundFetchTellsGitNotToAsk()
    {
        var (_, output, _) = await TestData.Git.ExecuteAsync(_working.Repository,
            ["-c", "alias.env=!echo $GIT_TERMINAL_PROMPT $GCM_INTERACTIVE $SSH_ASKPASS_REQUIRE", "env"],
            environment: RepositoryFetcher.NonInteractiveEnvironment).WaitAsync(_timeout);

        Assert.Equal("0 never never", output.Trim());
    }

    [Fact]
    public void FailedFetchesAreAWarningInTheStatusBar()
    {
        var failed = new Repository(@"C:\a", true) { FetchError = "fatal: could not read from remote repository" };
        var fine = new Repository(@"C:\b", true);

        var (summary, needsAttention) = RepositoryStatusViewModel.Summarize(new List<Repository> { failed, fine });

        Assert.True(needsAttention);
        Assert.Equal("⚠ Fetch failed in 1 repository", summary);
        Assert.Equal(("✓ Repositories up to date", false), RepositoryStatusViewModel.Summarize(new List<Repository> { fine }));
    }
}
