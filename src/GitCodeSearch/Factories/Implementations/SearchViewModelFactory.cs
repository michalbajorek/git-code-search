using GitCodeSearch.Git;
using GitCodeSearch.Model;
using GitCodeSearch.Services;
using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;
using Microsoft.Extensions.Logging;
using System;

namespace GitCodeSearch.Factories.Implementations;

internal sealed class SearchViewModelFactory(Func<IPreviewHost> getPreviewHost,
    ILogger<PreviewViewModel> logger,
    ISettingsService settingsService,
    IUserMessages userMessages,
    IRepositoryHelper repositoryHelper,
    IRemoteRepositoryProvider remoteRepositoryProvider,
    IFileContentProvider fileContentProvider,
    IBlameProvider blameProvider,
    IGitProcess gitProcess,
    ResultActions actions,
    SearchExporter exporter) : ISearchViewModelFactory
{
    private readonly LatestRequest _previewRequests = new();

    public SearchViewModel Create(string searchText, string author, Action<Repository?> onRepositorySearch)
    {
        var searchResultsViewModel = new SearchResultsViewModel(settingsService);
        var previewController = new PreviewController(logger, getPreviewHost(), userMessages, repositoryHelper,
            remoteRepositoryProvider, fileContentProvider, blameProvider, _previewRequests, searchResultsViewModel.FileHits);
        return new SearchViewModel(searchText, author, onRepositorySearch, settingsService, searchResultsViewModel, previewController, actions, exporter, gitProcess);
    }
}
