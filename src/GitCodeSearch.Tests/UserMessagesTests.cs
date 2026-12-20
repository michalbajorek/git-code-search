using GitCodeSearch.Model;
using GitCodeSearch.Search.Result;
using GitCodeSearch.ViewModels;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Tests;

/// <summary>
/// What the user is told and asked. The view model of a search reads the static <see cref="Settings.Current"/>, which these tests replace.
/// </summary>
[Collection(nameof(SettingsCollection))]
public sealed class UserMessagesTests : IDisposable
{
    private readonly Settings originalSettings_ = Settings.Current;
    private readonly string directory_ = Directory.CreateTempSubdirectory("GitCodeSearch.Tests").FullName;
    private readonly RecordedMessages messages_ = new();

    public UserMessagesTests() => Settings.Current = new Settings();

    public void Dispose()
    {
        Settings.Current = originalSettings_;
        Directory.Delete(directory_, true);
    }

    private sealed class PreviewHost : IPreviewHost
    {
        public PreviewViewModel? FilePreview => null;
        public bool IsPreviewVisible => false;
        public void ShowPreview(ViewModelBase? preview, bool reveal) { }
    }

    private SearchViewModel CreateSearch()
    {
        var search = new SearchViewModel("foo", string.Empty, _ => { }, new PreviewHost(), messages_);
        search.Results.Add(new FileContentSearchResult("foo bar", "src/a.cs", 3, 1, 3, TestData.FileContentQuery()));
        return search;
    }

    [Fact]
    public async Task SavesTheResultsWithoutAMessage()
    {
        string path = Path.Combine(directory_, "results.txt");
        using var search = CreateSearch();

        await search.SaveResultsAsync(path);

        Assert.Equal(search.Results[0].ToString(), Assert.Single(await File.ReadAllLinesAsync(path)));
        Assert.Empty(messages_.Warned);
    }

    [Fact]
    public async Task TellsInOneSentenceWhyTheResultsCannotBeSaved()
    {
        string path = Path.Combine(directory_, "results.txt");
        using var search = CreateSearch();

        // as when the file is open in another program
        await using (new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            await search.SaveResultsAsync(path);

        string message = Assert.Single(messages_.Warned);
        Assert.StartsWith($"The results could not be saved to {path}.", message, StringComparison.Ordinal);
        // neither the type of the error nor its stack trace
        Assert.DoesNotContain(nameof(IOException), message, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TellsThatAReadOnlyFileCannotBeSaved()
    {
        string path = Path.Combine(directory_, "results.txt");
        await File.WriteAllTextAsync(path, "before");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        using var search = CreateSearch();

        await search.SaveResultsAsync(path);

        File.SetAttributes(path, FileAttributes.Normal);
        Assert.Single(messages_.Warned);
        Assert.Equal("before", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public void TellsThatTheFolderOfTheRepositoryIsGone()
    {
        string gone = Path.Combine(directory_, "gone");
        using var search = CreateSearch();

        search.OpenRepositoryInTerminalCommand.Execute(new Repository(gone, true));

        Assert.Equal([$"Directory {gone} does not exist."], messages_.Warned);
    }

    [Fact]
    public void TellsThatTheRemoteHasNoWebPage()
    {
        SearchViewModel.OpenRemoteUrl(null, TestData.Repository, messages_);

        Assert.Contains("has no web page", Assert.Single(messages_.Informed), StringComparison.Ordinal);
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
        var (preview, blame) = await CreateBlamedPreviewAsync(repository, messages_);
        // as if fetched from a remote which has the commit
        repository.RunGit("update-ref", "refs/remotes/origin/main", blame.Hash);

        Assert.True(await preview.ConfirmCommitPageAsync(blame));
        Assert.Empty(messages_.Asked);
    }

    private static async Task<(PreviewViewModel Preview, LineBlame Blame)> CreateBlamedPreviewAsync(TemporaryGitRepository repository, IUserMessages messages)
    {
        repository.Commit("a.txt", "first\n");
        var hit = new FileContentSearchResult("first", "a.txt", 1, 1, 5, TestData.FileContentQuery(repository: repository.Repository));
        var preview = new PreviewViewModel(hit, "first\n", [], _ => { }, messages);
        await preview.LoadBlameAsync(CancellationToken.None);
        Assert.NotNull(preview.Blame);
        return (preview, preview.Blame);
    }
}
