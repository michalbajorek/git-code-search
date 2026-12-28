using GitCodeSearch.Model;
using GitCodeSearch.Services.Implementations;
using GitCodeSearch.Utilities;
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

    public GitProcessTests()
    {
        _repository = _temporary.Repository;
        _temporary.Commit("large.txt", string.Join("\n", Enumerable.Range(0, LargeLineCount).Select(i => $"line {i}")) + "\n");
    }

    public void Dispose() => _temporary.Dispose();

    [Fact]
    public async Task RunVoidAsyncEndsWhenGitWritesMuchOutput()
    {
        string error = await GitProcess.RunVoidAsync(_repository, ["show", "HEAD:large.txt"]).WaitAsync(_timeout);

        Assert.Empty(error);
    }

    [Fact]
    public async Task RunAsyncReturnsTheWholeOutput()
    {
        string output = await GitProcess.RunAsync(_repository, ["show", "HEAD:large.txt"]).WaitAsync(_timeout);

        Assert.Equal(LargeLineCount, output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Fact]
    public async Task RunVoidAsyncReturnsTheErrorOfFailedGit()
    {
        string error = await GitProcess.RunVoidAsync(_repository, ["show", "HEAD:missing.txt"]).WaitAsync(_timeout);

        Assert.Contains("missing.txt", error);
    }

    [Fact]
    public async Task RunLinesAsyncReturnsAllLines()
    {
        var lines = await CollectAsync(GitProcess.RunLinesAsync(_repository, ["show", "HEAD:large.txt"])).WaitAsync(_timeout);

        Assert.Equal(LargeLineCount, lines.Count);
        Assert.Equal("line 0", lines[0]);
    }

    [Fact]
    public async Task RunLinesAsyncGivesTheErrorSeparately()
    {
        string? error = null;

        var lines = await CollectAsync(GitProcess.RunLinesAsync(_repository, ["show", "HEAD:missing.txt"], onError: e => error = e)).WaitAsync(_timeout);

        Assert.Empty(lines);
        Assert.NotNull(error);
        Assert.Contains("missing.txt", error);
    }

    [Fact]
    public async Task RunLinesAsyncGivesNoErrorWhenGitSucceeds()
    {
        string? error = null;

        await CollectAsync(GitProcess.RunLinesAsync(_repository, ["show", "HEAD:large.txt"], onError: e => error = e)).WaitAsync(_timeout);

        Assert.Null(error);
    }

    [Fact]
    public async Task RunLinesAsyncCanStopEarly()
    {
        static async Task<string?> FirstAsync(IAsyncEnumerable<string> lines)
        {
            await foreach (var line in lines)
                return line;
            return null;
        }

        string? first = await FirstAsync(GitProcess.RunLinesAsync(_repository, ["show", "HEAD:large.txt"])).WaitAsync(_timeout);

        Assert.Equal("line 0", first);
    }

    [Fact]
    public async Task RunLinesAsyncStopsWhenCancelled()
    {
        using var cts = new CancellationTokenSource();
        int count = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var line in GitProcess.RunLinesAsync(_repository, ["show", "HEAD:large.txt"], cancellationToken: cts.Token))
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
    public async Task RunLinesAsyncEndsAtOnceWhenCancelledWhileGitIsSilent()
    {
        using var cts = new CancellationTokenSource();
        var lines = CollectAsync(GitProcess.RunLinesAsync(_repository, _silentGit, cancellationToken: cts.Token));

        await Task.Delay(500);
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => lines.WaitAsync(_cancelledEnd));
    }

    [Fact]
    public async Task RunWithErrorAsyncEndsAtOnceWhenCancelledWhileGitIsSilent()
    {
        using var cts = new CancellationTokenSource();
        var run = GitProcess.RunWithErrorAsync(_repository, _silentGit, cancellationToken: cts.Token);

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
            var branches = await CollectAsync(BranchProvider.GetBranchesAsync(new Repository(notRepository, true))).WaitAsync(_timeout);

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

        var files = await CollectAsync(GitProcess.RunLinesAsync(_repository, ["ls-files"])).WaitAsync(_timeout);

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
