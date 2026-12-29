using GitCodeSearch.Git;
using GitCodeSearch.Model;
using GitCodeSearch.Services;
using GitCodeSearch.Services.Implementations;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Tests;

/// <summary>
/// Runs the real git in a temporary repository.
/// </summary>
public sealed class GitProcessTests : IDisposable
{
    private static readonly TimeSpan _timeout = TestData.GitTimeout;

    /// <summary>
    /// Far more than the pipe buffer of a few kB, which git fills and then waits for when nobody reads the output.
    /// </summary>
    private const int LargeLineCount = 20_000;

    private readonly TemporaryGitRepository _temporary = new();
    private readonly Repository _repository;
    private readonly IGitProcess _gitProcess;
    private readonly IBranchProvider _branchProvider;
    public GitProcessTests()
    {
        var serviceProvider = new ServiceCollection()
            .AddLogging()
            .AddGitCodeSearchServices()
            .BuildServiceProvider();
        _gitProcess = serviceProvider.GetRequiredService<IGitProcess>();
        _branchProvider = serviceProvider.GetRequiredService<IBranchProvider>();
        _repository = _temporary.Repository;
        _temporary.Commit("large.txt", string.Join("\n", Enumerable.Range(0, LargeLineCount).Select(i => $"line {i}")) + "\n");
    }

    public void Dispose() => _temporary.Dispose();

    [Fact]
    public async Task ExecuteAsyncEndsWhenGitWritesMuchOutput()
    {
        var result = await _gitProcess.ExecuteAsync(_repository, ["show", "HEAD:large.txt"]).WaitAsync(_timeout);

        Assert.True(result.Succeeded);
        Assert.Empty(result.Error);
    }

    [Fact]
    public async Task GetOutputAsyncReturnsTheWholeOutput()
    {
        string output = await _gitProcess.GetOutputAsync(_repository, ["show", "HEAD:large.txt"]).WaitAsync(_timeout);

        Assert.Equal(LargeLineCount, output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Fact]
    public async Task ExecuteAsyncKeepsDiagnosticsOnSuccess()
    {
        var result = await _gitProcess.ExecuteAsync(_repository,
            ["-c", "alias.diagnostic=!echo message >&2", "diagnostic"]).WaitAsync(_timeout);

        Assert.True(result.Succeeded);
        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Output);
        Assert.Equal("message", result.Error.Trim());
    }

    [Fact]
    public async Task ExecuteAsyncPreservesExitCodeWhenGrepFindsNothing()
    {
        var result = await _gitProcess.ExecuteAsync(_repository, ["grep", "absent"]).WaitAsync(_timeout);

        Assert.False(result.Succeeded);
        Assert.Equal(1, result.ExitCode);
        Assert.Empty(result.Output);
        Assert.Empty(result.Error);
    }

    [Fact]
    public async Task ExecuteAsyncReturnsTheErrorOfFailedGit()
    {
        var result = await _gitProcess.ExecuteAsync(_repository, ["show", "HEAD:missing.txt"]).WaitAsync(_timeout);

        Assert.False(result.Succeeded);
        Assert.Contains("missing.txt", result.Error);
    }

    [Fact]
    public async Task StreamLinesAsyncReturnsAllLines()
    {
        var lines = await CollectAsync(_gitProcess.StreamLinesAsync(_repository, ["show", "HEAD:large.txt"])).WaitAsync(_timeout);

        Assert.Equal(LargeLineCount, lines.Count);
        Assert.Equal("line 0", lines[0]);
    }

    [Fact]
    public async Task StreamLinesAsyncGivesTheErrorSeparately()
    {
        string? error = null;

        var lines = await CollectAsync(_gitProcess.StreamLinesAsync(_repository, ["show", "HEAD:missing.txt"], onError: e => error = e)).WaitAsync(_timeout);

        Assert.Empty(lines);
        Assert.NotNull(error);
        Assert.Contains("missing.txt", error);
    }

    [Fact]
    public async Task StreamLinesAsyncGivesNoErrorWhenGitSucceeds()
    {
        string? error = null;

        await CollectAsync(_gitProcess.StreamLinesAsync(_repository, ["show", "HEAD:large.txt"], onError: e => error = e)).WaitAsync(_timeout);

        Assert.Null(error);
    }

    [Fact]
    public async Task StreamLinesAsyncCanStopEarly()
    {
        static async Task<string?> FirstAsync(IAsyncEnumerable<string> lines)
        {
            await foreach (var line in lines)
                return line;
            return null;
        }

        string? first = await FirstAsync(_gitProcess.StreamLinesAsync(_repository, ["show", "HEAD:large.txt"])).WaitAsync(_timeout);

        Assert.Equal("line 0", first);
    }

    [Fact]
    public async Task StreamLinesAsyncStopsWhenCancelled()
    {
        using var cts = new CancellationTokenSource();
        int count = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var line in _gitProcess.StreamLinesAsync(_repository, ["show", "HEAD:large.txt"], cancellationToken: cts.Token))
            {
                if (++count == 10)
                    cts.Cancel();
            }

            // the enumeration may also end quietly at a line boundary
            cts.Token.ThrowIfCancellationRequested();
        }).WaitAsync(_timeout);

        Assert.True(count < LargeLineCount);
    }

    /// <summary>
    /// git which prints nothing for a long time, like git log -S or a rare text in a large repository;
    /// the shell and sleep it starts keep the output of git open even when git itself is killed.
    /// </summary>
    private static readonly string[] _silentGit = ["-c", "alias.silent=!sleep 20; echo done", "silent"];

    /// <summary>
    /// A new search cancels the running one, which has to end at once instead of when git ends.
    /// </summary>
    private static readonly TimeSpan _cancelledEnd = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task StreamLinesAsyncEndsAtOnceWhenCancelledWhileGitIsSilent()
    {
        using var cts = new CancellationTokenSource();
        var lines = CollectAsync(_gitProcess.StreamLinesAsync(_repository, _silentGit, cancellationToken: cts.Token));

        await Task.Delay(500);
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => lines.WaitAsync(_cancelledEnd));
    }

    [Fact]
    public async Task ExecuteAsyncEndsAtOnceWhenCancelledWhileGitIsSilent()
    {
        using var cts = new CancellationTokenSource();
        var run = _gitProcess.ExecuteAsync(_repository, _silentGit, cancellationToken: cts.Token);

        await Task.Delay(500);
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(_cancelledEnd));
    }

    [Fact]
    public async Task BranchesOfAFailingRepositoryAreEmpty()
    {
        string notRepository = Path.Combine(_temporary.RootDirectory, "not-a-repository");
        Directory.CreateDirectory(notRepository);

        // git looks for a repository in the parent directories, the ceiling stops it at the temporary one
        Environment.SetEnvironmentVariable("GIT_CEILING_DIRECTORIES", _temporary.RootDirectory);
        try
        {
            var branches = await CollectAsync(_branchProvider.GetBranchesAsync(new Repository(notRepository, true))).WaitAsync(_timeout);

            Assert.Empty(branches);
        }
        finally
        {
            Environment.SetEnvironmentVariable("GIT_CEILING_DIRECTORIES", null);
        }
    }

    [Fact]
    public async Task PathsWithNonAsciiCharactersAreNotQuoted()
    {
        _temporary.Commit("zażółć.txt", "foo\n");

        var files = await CollectAsync(_gitProcess.StreamLinesAsync(_repository, ["ls-files"])).WaitAsync(_timeout);

        Assert.Contains("zażółć.txt", files);
    }

    internal static async Task<List<string>> CollectAsync(IAsyncEnumerable<string> lines)
    {
        List<string> result = [];
        await foreach (var line in lines)
            result.Add(line);
        return result;
    }
}
