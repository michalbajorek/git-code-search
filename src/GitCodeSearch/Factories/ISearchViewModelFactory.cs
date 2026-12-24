using GitCodeSearch.Model;
using GitCodeSearch.ViewModels;
using System;

namespace GitCodeSearch.Factories;

internal interface ISearchViewModelFactory
{
    SearchViewModel Create(string searchText, string author, Action<Repository?> onRepositorySearch);
}
