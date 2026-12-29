using GitCodeSearch.Model;
using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;
using System;

namespace GitCodeSearch.Factories.Implementations;

internal class SearchControllerFactory(ISearchViewModelFactory searchViewModelFactory, Settings settings) : ISearchControllerFactory
{
    public SearchController Create(Action<Repository?> OnRepositorySearch)
    {
        var searchController = new SearchController(OnRepositorySearch, searchViewModelFactory, settings);
        ThemeManager.ThemeChanged += searchController.RefreshResults;
        return searchController;
    }
}
