using GitCodeSearch.Model;
using GitCodeSearch.Services;
using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using System;

namespace GitCodeSearch.Factories;

internal sealed class SearchViewModelFactory(IServiceProvider serviceProvider,
    IUserMessages messages,
    IShellLauncher shellLauncher,
    IRepositoryHelper repositoryHelper) : ISearchViewModelFactory
{
    public SearchViewModel Create(string searchText, string author, Action<Repository?> onRepositorySearch)
    {
        IPreviewHost previewHost = serviceProvider.GetRequiredService<IPreviewHost>();
        return new SearchViewModel(searchText, author, onRepositorySearch, previewHost, messages, shellLauncher, repositoryHelper);
    }
}
