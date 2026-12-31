using GitCodeSearch.Converters;
using GitCodeSearch.Git.Implementations;
using GitCodeSearch.Search.Result;
using GitCodeSearch.Services;
using GitCodeSearch.Utilities;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace GitCodeSearch.ViewModels;

internal class PreviewViewModel(FileContentSearchResult searchResult,
    string content,
    IReadOnlyList<FileContentSearchResult> hits,
    Action<int> navigate,
    IUserMessages messages,
    IRepositoryHelper repositoryHelper,
    IRemoteRepositoryProvider remoteRepositoryProvider,
    IBlameProvider blameProvider,
    ILogger<PreviewViewModel> logger,
    LineBlame? previousBlame = null) : PreviewViewModelBase
{
    public FileContentSearchResult SearchResult { get; } = searchResult;
    public string Content { get; } = content;

    public override string FileName => SearchResult.ShortPath;
    public override string Details => $"{SearchResult.Query.Repository.Name}  {DirectoryNameConverter.GetDirectory(SearchResult.Path)}";
    public override string Title => $"{SearchResult.Query.Repository.Name}  {SearchResult.Path}";

    /// <summary>
    /// Results of the same search in the same file, sorted by line.
    /// </summary>
    public IReadOnlyList<FileContentSearchResult> Hits { get; } = hits;

    public int HitIndex { get; } = IndexOf(hits, searchResult);
    public int HitCount => Hits.Count;
    public string HitCounter => HitIndex < 0 ? $"{HitCount} hits in file" : $"Hit {HitIndex + 1} of {HitCount} in file";

    public ICommand NextHitCommand { get; } = new RelayCommand(() => navigate(1));
    public ICommand PreviousHitCommand { get; } = new RelayCommand(() => navigate(-1));

    #region Blame

    /// <summary>
    /// Who changed the line of the hit last, null when git cannot tell.
    /// Until it is read, the blame of the hit shown before in the same file, so the bar does not blink while moving from hit to hit.
    /// </summary>
    public LineBlame? Blame
    {
        get;
        private set
        {
            SetField(ref field, value);
            RaisePropertyChanged(nameof(IsBlameVisible));
            RaisePropertyChanged(nameof(BlameHash));
            RaisePropertyChanged(nameof(BlameText));
            RaisePropertyChanged(nameof(BlameToolTip));
        }
    } = previousBlame;

    /// <summary>
    /// Whether the blame of the hit is still being read: the bar shows the one of the hit before, dimmed, and its hash opens nothing.
    /// </summary>
    public bool IsBlameLoading
    {
        get;
        private set
        {
            SetField(ref field, value);
            RaisePropertyChanged(nameof(BlameToolTip));
        }
    } = true;

    public bool IsBlameVisible => Blame != null;

    /// <summary>
    /// Tells the age of the blame again ("5 minutes ago"), which grows while the preview stays open.
    /// </summary>
    public void RefreshBlameAge() => RaisePropertyChanged(nameof(BlameText));

    /// <summary>
    /// The link to the commit; empty for a line which is not committed.
    /// </summary>
    public string BlameHash => Blame is { IsCommitted: true } blame ? blame.ShortHash : string.Empty;

    public string BlameText => Blame switch
    {
        null => string.Empty,
        { IsCommitted: false } => "Not committed yet",
        var blame => $"{blame.Author} · {LineBlame.Ago(blame.Date, DateTimeOffset.Now)} · {blame.Summary}",
    };

    public string BlameToolTip => Blame switch
    {
        null => string.Empty,
        _ when IsBlameLoading => $"Reading who changed line {SearchResult.Line} last…",
        { IsCommitted: false } => $"Line {SearchResult.Line} was changed in the working tree and is not committed yet.",
        var blame => $"Line {SearchResult.Line} was changed last in {blame.Hash}\n"
            + $"{blame.Author} <{blame.AuthorMail}>, {blame.Date:yyyy-MM-dd HH:mm zzz}\n{blame.Summary}\n\nClick the hash to open the commit in the remote repository.",
    };

    /// <summary>
    /// Opens the commit of the blame in the remote repository. A commit on no remote branch may not be pushed yet, then the remote
    /// has no page for it; the user is asked first, as it may also be pushed and only left out of the branches,
    /// e.g. a commit of a pull request merged by squash or rebase, whose branch is deleted.
    /// </summary>
    public ICommand ShowBlameCommitCommand => field ??= new RelayCommand(async () =>
    {
        if (IsBlameLoading || Blame is not { IsCommitted: true } blame)
            return;

        var repository = SearchResult.Query.Repository;
        var remote = await remoteRepositoryProvider.GetRemoteRepositoryAsync(SearchResult.Query)
            .ConfigureAwait(true);

        // a remote without a web page is told by OpenRemoteUrl, a commit which may be only in this repository here
        if (remote != null && !await ConfirmCommitPageAsync(blame).ConfigureAwait(true))
            return;

        repositoryHelper.OpenRemoteUrl(remote?.GetCommitUrl(blame.Hash), repository);
    });

    /// <summary>
    /// Whether to open the page of the commit: true without a question when it is on a remote branch, else what the user answers.
    /// </summary>
    internal async Task<bool> ConfirmCommitPageAsync(LineBlame blame)
    {
        var repository = SearchResult.Query.Repository;

        return await remoteRepositoryProvider.IsCommitOnRemoteBranchAsync(repository, blame.Hash).ConfigureAwait(true)
            || messages.Confirm($"Commit {blame.ShortHash} is not on any remote branch of {repository.Name}. "
                + "If it is not pushed yet, the remote repository has no page for it; "
                + "a commit of a merged pull request whose branch is deleted may still have one.\n\nOpen it anyway?");
    }

    /// <summary>
    /// Reads the blame of the hit; started when the preview is created, the preview is shown without waiting for it.
    /// </summary>
    public async Task LoadBlameAsync(CancellationToken cancellationToken)
    {
        LineBlame? blame;
        try
        {
            blame = await blameProvider.GetBlameAsync(SearchResult, cancellationToken)
                .ConfigureAwait(true);
        }
        // like the preview itself: git which cannot run, e.g. in a repository folder which is gone, leaves no blame, not an error box
        catch (Exception e) when (GitProcess.IsGitFailure(e))
        {
            logger.ReadBlameFailed(e);
            blame = null;
        }

        // a newer request replaces the preview, this one is not shown any more
        if (cancellationToken.IsCancellationRequested)
            return;

        Blame = blame;
        IsBlameLoading = false;
    }

    #endregion

    public bool SharesContentWith(PreviewViewModel? other) => other != null && SharesContentWith(other.SearchResult);

    /// <summary>
    /// True for a result in the same file found by the same run of the search, whose content is the one read for this preview.
    /// A new search reads the file again: it may have changed since, and the lines of its results are those of the new content.
    /// Every run creates its own queries, so the same query object means the same run.
    /// </summary>
    public bool SharesContentWith(FileContentSearchResult other)
    {
        return ReferenceEquals(other.Query, SearchResult.Query)
            && string.Equals(other.FullPath, SearchResult.FullPath, StringComparison.OrdinalIgnoreCase);
    }

    private static int IndexOf(IReadOnlyList<FileContentSearchResult> hits, FileContentSearchResult searchResult)
    {
        int low = 0;
        int high = hits.Count;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            if (hits[middle].Line < searchResult.Line)
                low = middle + 1;
            else
                high = middle;
        }

        for (int i = low; i < hits.Count && hits[i].Line == searchResult.Line; i++)
        {
            if (ReferenceEquals(hits[i], searchResult))
                return i;
        }
        return -1;
    }
}
