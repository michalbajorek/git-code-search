using GitCodeSearch.Model;
using GitCodeSearch.Services;
using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;
using System;

namespace GitCodeSearch.Factories.Implementations;

internal class SearchControllerFactory(ISearchViewModelFactory searchViewModelFactory, ISettingsService settingsService) : ISearchControllerFactory
{
    public SearchController Create(Action<Repository?> OnRepositorySearch)
    {
        var searchController = new SearchController(OnRepositorySearch, searchViewModelFactory, settingsService.Current);
        ThemeManager.ThemeChanged += searchController.RefreshResults;
        return searchController;
    }
}
