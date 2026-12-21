using GitCodeSearch.Utilities;
using GitCodeSearch.Views;
using Microsoft.Web.WebView2.Core;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GitCodeSearch.Tests;

public sealed class LogFileTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("GitCodeSearchLog").FullName;

    // the folder of the log does not exist at the first start
    private string LogPath => Path.Combine(_directory, "GitCodeSearch", "log.txt");

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void EntriesAreAppendedWithTheirTime()
    {
        new LogFile(LogPath, 1000).Write("first");
        new LogFile(LogPath, 1000).Write("second");

        var lines = File.ReadAllLines(LogPath);
        Assert.Equal(2, lines.Length);
        Assert.Matches(@"^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d{3} first$", lines[0]);
        Assert.EndsWith(" second", lines[1]);
    }

    [Fact]
    public void FullFileIsKeptAsTheOldOne()
    {
        var log = new LogFile(LogPath, maxLength: 10);

        log.Write("first");
        log.Write("second");
        log.Write("third");

        Assert.Equal(Path.Combine(_directory, "GitCodeSearch", "log.old.txt"), log.OldPath);
        Assert.EndsWith(" second", Assert.Single(File.ReadAllLines(log.OldPath)));
        Assert.EndsWith(" third", Assert.Single(File.ReadAllLines(LogPath)));
    }

    [Fact]
    public void RepeatedEntryIsWrittenOnceAndCounted()
    {
        var log = new LogFile(LogPath, 1000);

        for (int i = 0; i < 100; i++)
            log.Write("again");
        log.Write("other");

        var lines = File.ReadAllLines(LogPath);
        Assert.Equal(3, lines.Length);
        Assert.Equal("(repeated 99 more times)", lines[1]);
    }

    [Fact]
    public void FileWhichCannotBeWrittenDoesNotFail()
    {
        var log = new LogFile(LogPath, 1000);
        log.Write("first");

        using (File.Open(LogPath, FileMode.Open, FileAccess.Read, FileShare.None))
            log.Write("lost");
        log.Write("last");

        Assert.Equal(["first", "last"], File.ReadAllLines(LogPath).Select(line => line.Split(' ')[^1]));
    }

    [Fact]
    public void EntriesOfSeveralThreadsAreAllWritten()
    {
        var log = new LogFile(LogPath, 100_000);

        Parallel.For(0, 200, i => log.Write($"entry {i}"));

        Assert.Equal(200, File.ReadAllLines(LogPath).Length);
    }

    [Fact]
    public void PreviewTellsWhyItCannotStart()
    {
        Assert.Contains("WebView2 Runtime, which is not installed", PreviewFailureView.Describe(new WebView2RuntimeNotFoundException()));
        Assert.Equal("The preview cannot start: no access", PreviewFailureView.Describe(new UnauthorizedAccessException("no access")));
    }
}
