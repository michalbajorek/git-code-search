using GitCodeSearch.Model;
using GitCodeSearch.Search.Result;
using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Tests;

public sealed class UserMessagesTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("GitCodeSearch.Tests").FullName;
    private readonly RecordedMessages _messages = new();
    private readonly RecordedLauncher _launcher = new();

    public void Dispose()
    {
        Directory.Delete(_directory, true);
    }

    private SearchViewModel CreateSearch()
    {
        var search = TestSearchFactory.Create(messages: _messages, launcher: _launcher).Create("foo", string.Empty, _ => { });
        search.Results.Add(new FileContentSearchResult("foo bar", "src/a.cs", 3, 1, 3, TestData.FileContentQuery()));
        return search;
    }

    [Fact]
    public async Task MarkdownExportKeepsTheOriginalTabWhenItIsReused()
    {
        using var repo = new TemporaryGitRepository();
        using var tab = CreateSearch();
        tab.Results.Clear();
        var query = TestData.FileContentQuery(repository: repo.Repository);
        tab.Results.Add(new FileContentSearchResult("first hit", "a.txt", 1, 1, 3, query));
        var path = Path.Combine(_directory, "results.md");

        var export = tab.SaveResultsAsync(path);
        tab.Initialize("next", "");
        await export.WaitAsync(TestData.GitTimeout);

        string markdown = await File.ReadAllTextAsync(path);
        Assert.Contains("first hit", markdown);
        Assert.Contains("Search results for `foo`", markdown);
        Assert.DoesNotContain("next", markdown);
        Assert.Empty(_messages.Warned);
    }

    [Fact]
    public async Task SavesTheResultsWithoutAMessage()
    {
        string path = Path.Combine(_directory, "results.txt");
        using var search = CreateSearch();

        await search.SaveResultsAsync(path);

        Assert.Equal(search.Results[0].ToString(), Assert.Single(await File.ReadAllLinesAsync(path)));
        Assert.Empty(_messages.Warned);
    }

    [Fact]
    public async Task TellsInOneSentenceWhyTheResultsCannotBeSaved()
    {
        string path = Path.Combine(_directory, "results.txt");
        using var search = CreateSearch();

        // as when the file is open in another program
        await using (new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            await search.SaveResultsAsync(path);

        string message = Assert.Single(_messages.Warned);
        Assert.StartsWith($"The results could not be saved to {path}.", message, StringComparison.Ordinal);
        // neither the type of the error nor its stack trace
        Assert.DoesNotContain(nameof(IOException), message, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TellsThatAReadOnlyFileCannotBeSaved()
    {
        string path = Path.Combine(_directory, "results.txt");
        await File.WriteAllTextAsync(path, "before");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        using var search = CreateSearch();

        await search.SaveResultsAsync(path);

        File.SetAttributes(path, FileAttributes.Normal);
        Assert.Single(_messages.Warned);
        Assert.Equal("before", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public void TellsThatTheFolderOfTheRepositoryIsGone()
    {
        string gone = Path.Combine(_directory, "gone");
        using var search = CreateSearch();

        search.OpenRepositoryInTerminalCommand.Execute(new Repository(gone, true));

        Assert.Equal([$"Directory {gone} does not exist."], _messages.Warned);
    }

    [Fact]
    public void TellsThatTheRemoteHasNoWebPage()
    {
        new RepositoryHelper(_launcher, _messages).OpenRemoteUrl(null, TestData.Repository);

        Assert.Contains("has no web page", Assert.Single(_messages.Informed), StringComparison.Ordinal);
        Assert.Empty(_launcher.Opened);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AsksBeforeOpeningACommitOnNoRemoteBranch(bool answer)
    {
        using var repository = new TemporaryGitRepository();
        var messages = new RecordedMessages(answer);
        var (preview, blame) = await CreateBlamedPreviewAsync(repository, messages);

        Assert.Equal(answer, await preview.ConfirmCommitPageAsync(blame));
        Assert.Contains(blame.ShortHash, Assert.Single(messages.Asked), StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpensAPushedCommitWithoutAsking()
    {
        using var repository = new TemporaryGitRepository();
        var (preview, blame) = await CreateBlamedPreviewAsync(repository, _messages);
        // as if fetched from a remote which has the commit
        repository.RunGit("update-ref", "refs/remotes/origin/main", blame.Hash);

        Assert.True(await preview.ConfirmCommitPageAsync(blame));
        Assert.Empty(_messages.Asked);
    }

    private static async Task<(PreviewViewModel Preview, LineBlame Blame)> CreateBlamedPreviewAsync(TemporaryGitRepository repository, IUserMessages messages)
    {
        repository.Commit("a.txt", "first\n");
        var hit = new FileContentSearchResult("first", "a.txt", 1, 1, 5, TestData.FileContentQuery(repository: repository.Repository));
        var preview = new PreviewViewModel(hit, "first\n", [], _ => { }, messages, new RepositoryHelper(new RecordedLauncher(), messages),
            TestData.RemoteRepositoryProvider, TestData.BlameProvider, NullLogger<PreviewViewModel>.Instance);
        await preview.LoadBlameAsync(CancellationToken.None);
        Assert.NotNull(preview.Blame);
        return (preview, preview.Blame);
    }
}
