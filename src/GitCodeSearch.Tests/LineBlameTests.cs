using GitCodeSearch.Model;
using GitCodeSearch.Search.Result;
using GitCodeSearch.Services.Implementations;
using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Tests;

public class LineBlameTests
{
    private const string Committed = """
        4bf983dede363319e83ef3a5e6fd3fe1a41eec5e 8 8 1
        author Michał Bajorek
        author-mail <michal@example.com>
        author-time 1797238034
        author-tz +0100
        committer Michał Bajorek
        committer-mail <michal@example.com>
        committer-time 1797238034
        committer-tz +0100
        summary Generate the P/Invoke code with LibraryImport
        previous 9ef103f9d9307adcee742172b3cc991077d184ab src/a.cs
        filename src/a.cs
        	internal class PreviewViewModel(
        """;

    [Fact]
    public void ParsesTheCommitOfTheLine()
    {
        var blame = LineBlame.Parse(Committed.Replace("\n", "\r\n", StringComparison.Ordinal));

        Assert.NotNull(blame);
        Assert.Equal("4bf983dede363319e83ef3a5e6fd3fe1a41eec5e", blame.Hash);
        Assert.Equal("4bf983d", blame.ShortHash);
        Assert.Equal("Michał Bajorek", blame.Author);
        Assert.Equal("michal@example.com", blame.AuthorMail);
        Assert.Equal("Generate the P/Invoke code with LibraryImport", blame.Summary);
        Assert.Equal(TimeSpan.FromHours(1), blame.Date.Offset);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1797238034), blame.Date);
        Assert.True(blame.IsCommitted);
    }

    [Fact]
    public void RecognizesALineWhichIsNotCommitted()
    {
        var blame = LineBlame.Parse("""
            0000000000000000000000000000000000000000 113 113 1
            author Not Committed Yet
            author-mail <not.committed.yet>
            author-time 1797490033
            author-tz -0530
            summary Version of README.md from README.md
            filename README.md
            	x
            """);

        Assert.NotNull(blame);
        Assert.False(blame.IsCommitted);
        Assert.Equal(new TimeSpan(-5, -30, 0), blame.Date.Offset);
    }

    [Theory]
    [InlineData("")]
    [InlineData("fatal: no such path 'x' in HEAD")]
    [InlineData("4bf983dede363319e83ef3a5e6fd3fe1a41eec5e 8 8 1\nauthor Someone")]
    public void ReturnsNullForNoBlame(string output)
    {
        Assert.Null(LineBlame.Parse(output));
    }

    [Theory]
    [InlineData(0, "just now")]
    [InlineData(1, "1 minute ago")]
    [InlineData(59, "59 minutes ago")]
    [InlineData(60, "1 hour ago")]
    [InlineData(60 * 24 * 3, "3 days ago")]
    [InlineData(60 * 24 * 65, "2 months ago")]
    [InlineData(60 * 24 * 359, "11 months ago")]
    [InlineData(60 * 24 * 362, "1 year ago")]
    [InlineData(60 * 24 * 800, "2 years ago")]
    public void TellsHowLongAgo(int minutes, string expected)
    {
        var now = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

        Assert.Equal(expected, LineBlame.Ago(now.AddMinutes(-minutes), now));
    }

    [Fact]
    public async Task KeepsTheBlameOfTheHitBeforeUntilItsOwnIsRead()
    {
        using var repository = new TemporaryGitRepository();
        repository.Commit("a.txt", "first\n");
        var before = new LineBlame("4bf983dede363319e83ef3a5e6fd3fe1a41eec5e", "Someone", "s@example.com", DateTimeOffset.Now, "Before");
        var preview = new PreviewViewModel(
            new FileContentSearchResult("first", "a.txt", 1, 1, 5, TestData.FileContentQuery(repository: repository.Repository)), "first\n", [], _ => { }, new RecordedMessages(),
            new RepositoryHelper(new RecordedLauncher(), new RecordedMessages()), TestData.RemoteRepositoryProvider, TestData.BlameProvider, NullLogger<PreviewViewModel>.Instance,
            before);

        Assert.Same(before, preview.Blame);
        Assert.True(preview.IsBlameLoading);

        await preview.LoadBlameAsync(CancellationToken.None);

        Assert.False(preview.IsBlameLoading);
        Assert.NotNull(preview.Blame);
        Assert.Equal("Add a.txt", preview.Blame.Summary);
    }

    [Fact]
    public async Task LeavesNoBlameWhenGitCannotRun()
    {
        // the folder of the repository is gone, git cannot start in it
        var gone = new Repository(System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N")), true);
        var preview = new PreviewViewModel(
            new FileContentSearchResult("first", "a.txt", 1, 1, 5, TestData.FileContentQuery(repository: gone)),
            "first\n", [], _ => { }, new RecordedMessages(),
            new RepositoryHelper(new RecordedLauncher(), new RecordedMessages()), TestData.RemoteRepositoryProvider, TestData.BlameProvider, NullLogger<PreviewViewModel>.Instance);

        await preview.LoadBlameAsync(CancellationToken.None);

        Assert.Null(preview.Blame);
        Assert.False(preview.IsBlameVisible);
    }
}
