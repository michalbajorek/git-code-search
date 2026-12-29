using GitCodeSearch.Git;
using GitCodeSearch.Model;
using GitCodeSearch.Services;
using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;
using System;

namespace GitCodeSearch.Factories.Implementations;

internal sealed class SearchViewModelFactory(Func<IPreviewHost> getPreviewHost,
    ISettingsService settings,
    IUserMessages messages,
    IShellLauncher shellLauncher,
    IRepositoryHelper repositoryHelper,
    IGitProcess gitProcess) : ISearchViewModelFactory
{
    private readonly SearchExporter _exporter = new(messages);
    private readonly ResultActions _actions = new(settings, messages, shellLauncher, repositoryHelper);
    private readonly LatestRequest _previewRequests = new();

    public SearchViewModel Create(string searchText, string author, Action<Repository?> onRepositorySearch)
    {
        var presentation = new SearchResultsViewModel(settings.Current);
        var preview = new PreviewController(getPreviewHost(), messages, repositoryHelper, _previewRequests, presentation.FileHits);
        return new SearchViewModel(searchText, author, onRepositorySearch, settings.Current, presentation, preview, _actions, _exporter, gitProcess);
    }
}
