using GitCodeSearch.Model;
using GitCodeSearch.Search;
using GitCodeSearch.Search.Result;
using GitCodeSearch.Utilities;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace GitCodeSearch.Tests;

/// <summary>
/// The links need the address of the remote, read by the real git from a temporary repository.
/// </summary>
public sealed class MarkdownExporterTests : IDisposable
{
    private const string Url = "https://github.com/org/repo";

    private static readonly DateTime _date = new(2026, 12, 19, 8, 5, 0);

    private readonly TemporaryGitRepository _temporary = new();

    public void Dispose() => _temporary.Dispose();

    private Repository Repository => _temporary.Repository;

    private void SetRemote(string url = Url + ".git") => _temporary.RunGit("remote", "add", "origin", url);

    private FileContentSearchResult FileResult(string text = "foo", string path = "src/a.cs", int line = 12, Branch? branch = null) =>
        new(text, path, line, 1, 3, TestData.FileContentQuery(branch: branch ?? TestData.RemoteBranch, repository: Repository));

    private CommitMessageSearchResult CommitResult(string message = "Fix", string author = "Jan") =>
        new(message, "abc1234", "abc1234ffff", author, _date, TestData.CommitMessageQuery(branch: TestData.RemoteBranch, repository: Repository));

    private CodeHistorySearchResult HistoryResult(FileChangeType changeType) =>
        new("Fix", "abc1234", "abc1234ffff", "parent1", "Jan", _date, changeType, "src/a.cs", "src/a.cs",
            TestData.CodeHistoryQuery(branch: TestData.RemoteBranch, repository: Repository));

    private static async Task<string[]> ExportAsync(string search, string author, params ISearchResult[] results)
    {
        string markdown = await MarkdownExporter.ExportAsync(TestData.RemoteRepositoryProvider, search, author, results).WaitAsync(TestData.GitTimeout);
        return markdown.Split(Environment.NewLine);
    }

    private static async Task<string[]> ExportAsync(params ISearchResult[] results) => await ExportAsync("foo", string.Empty, results);

    /// <summary>
    /// The row of the only result.
    /// </summary>
    private static async Task<string> ExportRowAsync(ISearchResult result)
    {
        var lines = await ExportAsync(result);
        return Assert.Single(lines, line => line.StartsWith("| ", StringComparison.Ordinal) && !line.StartsWith("| ---", StringComparison.Ordinal)
            && !line.StartsWith("| File", StringComparison.Ordinal) && !line.StartsWith("| Commit", StringComparison.Ordinal));
    }

    #region Document

    [Fact]
    public async Task WritesTheSearchAndATablePerRepository()
    {
        SetRemote();

        var lines = await ExportAsync("foo", "Jan_K", FileResult(), FileResult("foo();", line: 20));

        Assert.Matches(@"^- Exported: \d{4}-\d\d-\d\d \d\d:\d\d$", lines[5]);
        lines[5] = "- Exported";
        Assert.Equal(
            [
                "# Search results for `foo`",
                "",
                @"- Author: Jan\_K",
                "- Branch: origin/main",
                "- Results: 2 in 1 repository",
                "- Exported",
                "",
                "## repository",
                "",
                "| File | Line | Code |",
                "| --- | ---: | --- |",
                $"| [src/a.cs]({Url}/blob/main/src/a.cs#L12) | 12 | `foo` |",
                $"| [src/a.cs]({Url}/blob/main/src/a.cs#L20) | 20 | `foo();` |",
                "",
                "",
            ],
            lines);
    }

    [Fact]
    public async Task SearchByAuthorOnlyHasNoTextInTheTitle()
    {
        var lines = await ExportAsync(string.Empty, "Jan");

        Assert.Equal("# Search results", lines[0]);
        Assert.Equal("- Author: Jan", lines[2]);
        Assert.Equal("- Results: 0 in 0 repositories", lines[3]);
    }

    [Fact]
    public async Task EachRepositoryHasItsHeading()
    {
        // without matches: their links would need a repository which exists
        var lines = await ExportAsync(
            new InactiveRepositorySearchResult(new Repository(@"C:\work\first_one", false), 2),
            new InactiveRepositorySearchResult(new Repository(@"C:\work\second", false), 1));

        Assert.Equal([@"## first\_one", "## second"], lines.Where(line => line.StartsWith("## ", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task MessagesComeBeforeTheTableAndAreNotCounted()
    {
        var query = TestData.FileContentQuery(branch: TestData.RemoteBranch, repository: Repository);

        var lines = await ExportAsync(FileResult(), new BinaryFileSearchResult("a.dll", query), new ErrorSearchResult(query, "fatal:\nbad <x>"));

        Assert.Contains("- Results: 1 in 1 repository", lines);
        int heading = Array.IndexOf(lines, "## repository");
        Assert.Equal(
            ["", "- Binary file a.dll matches", @"- Error: fatal: bad \<x\>", "", "| File | Line | Code |"],
            lines[(heading + 1)..(heading + 6)]);
    }

    #endregion

    #region Rows

    [Fact]
    public async Task CommitLinksToItsPage()
    {
        SetRemote();

        Assert.Equal($"| [abc1234]({Url}/commit/abc1234) | 2026-12-19 08:05 | Jan | Fix |", await ExportRowAsync(CommitResult()));
    }

    [Theory]
    [InlineData(nameof(FileChangeType.Modified), "M", "abc1234ffff")]
    [InlineData(nameof(FileChangeType.Deleted), "-", "parent1")]
    public async Task ChangedFileLinksToTheCommitWhichHasIt(string changeType, string symbol, string revision)
    {
        SetRemote();

        Assert.Equal($"| [abc1234]({Url}/commit/abc1234) | 2026-12-19 08:05 | Jan | {symbol} | [src/a.cs]({Url}/blob/{revision}/src/a.cs) | Fix |",
            await ExportRowAsync(HistoryResult(Enum.Parse<FileChangeType>(changeType))));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("C:/repos/origin")]
    public async Task RemoteWithoutAWebPageGivesNoLinks(string? remote)
    {
        if (remote != null)
            SetRemote(remote);

        Assert.Equal("| src/a.cs | 12 | `foo` |", await ExportRowAsync(FileResult()));
        Assert.Equal("| abc1234 | 2026-12-19 08:05 | Jan | Fix |", await ExportRowAsync(CommitResult()));
        Assert.Equal("| abc1234 | 2026-12-19 08:05 | Jan | M | src/a.cs | Fix |", await ExportRowAsync(HistoryResult(FileChangeType.Modified)));
    }

    [Fact]
    public async Task ResultOfTheWorkingTreeLinksToTheBranchCheckedOut()
    {
        _temporary.RunGit("checkout", "--quiet", "-b", "feature/x");
        _temporary.Commit("a.txt", "foo\n");
        SetRemote();

        Assert.Equal($"| [src/a.cs]({Url}/blob/feature/x/src/a.cs#L12) | 12 | `foo` |", await ExportRowAsync(FileResult(branch: Branch.Empty)));
    }

    [Fact]
    public async Task LinkSurvivesCharactersWhichWouldEndIt()
    {
        SetRemote("https://example.com/org/repo(1)");

        Assert.Equal(@"| [src/\[a\] (1).cs](https://example.com/org/repo%281%29/blob/main/src/%5Ba%5D%20%281%29.cs#L12) | 12 | `foo` |",
            await ExportRowAsync(FileResult(path: "src/[a] (1).cs")));
    }

    #endregion

    #region Text

    [Fact]
    public async Task MarkdownInMessagesIsEscaped()
    {
        Assert.Equal(@"| abc1234 | 2026-12-19 08:05 | a\|b | \*x\* \_y\_ \`z\` \[l\] \<t\> \\ |",
            await ExportRowAsync(CommitResult(@"*x* _y_ `z` [l] <t> \", "a|b")));
    }

    [Theory]
    [InlineData("  foo  ", "`foo`")]
    [InlineData("", "")]
    [InlineData("a || b", @"`a \|\| b`")]
    [InlineData("a `b` c", "`` a `b` c ``")]
    [InlineData("a ``b`` c", "``` a ``b`` c ```")]
    [InlineData("```csharp", "```` ```csharp ````")]
    public async Task CodeIsACodeSpanInTheCell(string text, string expected)
    {
        Assert.Equal($"| src/a.cs | 12 | {expected} |", await ExportRowAsync(FileResult(text)));
    }

    [Fact]
    public async Task PipeOfTheSearchIsNotEscapedInTheTitle()
    {
        // only a table needs the backslash, anywhere else a code span shows it
        Assert.Equal("# Search results for `foo|bar`", (await ExportAsync("foo|bar", string.Empty))[0]);
    }

    [Theory]
    [InlineData(200, "")]
    [InlineData(201, "…")]
    public async Task LongLineIsCut(int length, string end)
    {
        Assert.Equal($"| src/a.cs | 12 | `{new string('x', 200)}{end}` |", await ExportRowAsync(FileResult(new string('x', length))));
    }

    [Fact]
    public async Task LongLineIsNotCutWithinACharacter()
    {
        // an emoji is two chars, the limit is between them; a half of it is no valid text
        Assert.Equal($"| src/a.cs | 12 | `{new string('x', 199)}…` |", await ExportRowAsync(FileResult(new string('x', 199) + "😀 end")));
    }

    #endregion
}
