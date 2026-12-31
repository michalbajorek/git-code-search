using GitCodeSearch.Model;
using GitCodeSearch.ViewModels;
using System;

namespace GitCodeSearch.Factories;

internal interface ISearchControllerFactory
{
    SearchController Create(Action<Repository?> onRepositorySearch);
}
