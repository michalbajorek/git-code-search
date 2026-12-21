using GitCodeSearch.Model;
using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;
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

    private readonly TemporaryGitRepository _origin = new();
    private readonly TemporaryGitRepository _failing = new();
    private readonly TemporaryGitRepository _working = new();

    public FetchTests()
    {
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
        var repositories = new Repositories { _failing.Repository, _working.Repository };

        await repositories.FetchAllAsync(_ => { }, CancellationToken.None).WaitAsync(_timeout);

        Assert.NotNull(_failing.Repository.FetchError);
        Assert.Null(_working.Repository.FetchError);
    }

    [Fact]
    public async Task SuccessfulFetchClearsThePreviousError()
    {
        _working.Repository.FetchError = "an earlier failure";

        await new Repositories { _working.Repository }.FetchAllAsync(_ => { }, CancellationToken.None).WaitAsync(_timeout);

        Assert.Null(_working.Repository.FetchError);
    }

    [Fact]
    public async Task FetchTakingTooLongIsStoppedAndTheNextRepositoryIsFetched()
    {
        // ssh which waits as for a passphrase nobody types; the arguments git adds end in the comment
        _failing.RunGit("remote", "set-url", "origin", "ssh://example.invalid/repo.git");
        _failing.RunGit("config", "core.sshCommand", "sleep 20 #");
        var repositories = new Repositories { _failing.Repository, _working.Repository };

        var stopwatch = Stopwatch.StartNew();
        await repositories.FetchAllAsync(_ => { }, CancellationToken.None, interactive: false, TimeSpan.FromSeconds(1)).WaitAsync(_timeout);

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
            () => new Repositories { _failing.Repository }.FetchAllAsync(_ => { }, cts.Token, interactive: false, TimeSpan.FromMinutes(5)).WaitAsync(_timeout));

        Assert.Null(_failing.Repository.FetchError);
    }

    [Fact]
    public async Task BackgroundFetchTellsGitNotToAsk()
    {
        var (output, _) = await GitProcess.RunWithErrorAsync(_working.Repository,
            ["-c", "alias.env=!echo $GIT_TERMINAL_PROMPT $GCM_INTERACTIVE $SSH_ASKPASS_REQUIRE", "env"],
            environment: Repository.NonInteractiveEnvironment).WaitAsync(_timeout);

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
