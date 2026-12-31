using GitCodeSearch.Git.Implementations;
using GitCodeSearch.Search.Result;
using GitCodeSearch.Services;
using GitCodeSearch.Utilities;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.ViewModels;

internal sealed class PreviewController(ILogger<PreviewViewModel> logger, IPreviewHost host, IUserMessages messages, IRepositoryHelper repositoryHelper,
    IRemoteRepositoryProvider remoteRepositoryProvider, IFileContentProvider fileContentProvider, IBlameProvider blameProvider,
    LatestRequest requests, FileHitIndex fileHits)
{
    private CancellationToken _request;

    public event Action<ISearchResult, int>? AdjacentResultRequested;

    public void Cancel() => requests.Cancel(_request);

    /// <summary>
    /// Shows the selected result in the preview pane when the pane is open; results without a preview empty it.
    /// Not a command: a command cannot run again while it runs, so a quick selection change would be lost.
    /// </summary>
    public async Task UpdatePreviewAsync(ISearchResult? result)
    {
        if (!host.IsPreviewVisible)
            return;

        try
        {
            await ShowPreviewInternalAsync(result, reveal: false, CancellationToken.None)
                .ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // a newer selection cancels the preview
        }
        catch (Exception e) when (GitProcess.IsGitFailure(e))
        {
            logger.LoadPreviewFailed(e);
        }
    }

    private async Task ShowPreviewInternalAsync(ISearchResult? result, bool reveal, CancellationToken cancellationToken)
    {
        // a quick selection change stops the git show of the result left behind
        var request = _request = requests.Start(cancellationToken);

        PreviewViewModelBase? preview = result switch
        {
            FileContentSearchResult fileResult => await CreateFilePreviewAsync(fileResult, request).ConfigureAwait(true),
            CodeHistorySearchResult historyResult => await CreateDiffPreviewAsync(historyResult, request).ConfigureAwait(true),
            _ => null
        };

        // a newer request cancels this one
        if (!request.IsCancellationRequested)
            host.ShowPreview(preview, reveal);
    }

    private async Task<PreviewViewModel> CreateFilePreviewAsync(FileContentSearchResult searchResult, CancellationToken cancellationToken)
    {
        var hits = fileHits.GetHits(searchResult);

        void navigate(int direction) => AdjacentResultRequested?.Invoke(searchResult, direction);

        var previous = host.FilePreview is PreviewViewModel file && file.SharesContentWith(searchResult) ? file : null;
        string content = previous != null
            ? previous.Content
            : await fileContentProvider.GetContentAsync(searchResult, cancellationToken)
                .ConfigureAwait(true);

        // moving to another hit in the same file keeps the blame bar, dimmed, until the blame of the new hit comes in
        var preview = new PreviewViewModel(searchResult, content, hits, navigate, messages, repositoryHelper, remoteRepositoryProvider, blameProvider, logger, previous?.Blame);
        // the preview is shown at once, the blame comes in when git has read it; a newer request cancels it
        preview.LoadBlameAsync(cancellationToken).Forget();
        return preview;
    }

    private async Task<DiffPreviewViewModel> CreateDiffPreviewAsync(CodeHistorySearchResult searchResult, CancellationToken cancellationToken)
    {
        var (original, modified) = await fileContentProvider.GetChangeAsync(searchResult, cancellationToken)
            .ConfigureAwait(true);
        return new DiffPreviewViewModel(searchResult, original, modified);
    }

    public Task ShowPreviewAsync(FileContentSearchResult searchResult, CancellationToken cancellationToken) =>
        ShowPreviewInternalAsync(searchResult, reveal: true, cancellationToken);

    public Task ShowDiffAsync(CodeHistorySearchResult searchResult, CancellationToken cancellationToken) =>
        ShowPreviewInternalAsync(searchResult, reveal: true, cancellationToken);
}
