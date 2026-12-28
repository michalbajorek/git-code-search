using GitCodeSearch.Model;
using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;
using System;

namespace GitCodeSearch.Factories;

internal class SearchControllerFactory(ISearchViewModelFactory searchViewModelFactory) : ISearchControllerFactory
{
    public SearchController Create(Action<Repository?> OnRepositorySearch)
    {
        var searchController = new SearchController(OnRepositorySearch, searchViewModelFactory);
        ThemeManager.ThemeChanged += searchController.RefreshResults;
        return searchController;
    }
}
