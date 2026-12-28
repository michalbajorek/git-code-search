using GitCodeSearch.Factories;
using GitCodeSearch.Services.Implementations;
using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;
using GitCodeSearch.Views;
using Microsoft.Extensions.DependencyInjection;

namespace GitCodeSearch.Services
{
    internal static class ServiceCollectionExtensions
    {
        extension(IServiceCollection services)
        {
            public IServiceCollection AddGitCodeSearchServices()
            {
                services.AddSingleton<MainWindow>();
                services.AddSingleton<MainViewModel>();
                services.AddSingleton<IPreviewHost>(provider => provider.GetRequiredService<MainViewModel>());
                services.AddSingleton<IMessageDialogs, MessageDialogs>();
                services.AddSingleton<MessageBarViewModel>();
                services.AddSingleton<UserMessages>();
                services.AddSingleton<IUserMessages>(provider => provider.GetRequiredService<UserMessages>());
                services.AddSingleton<IShellLauncher, ShellLauncher>();
                services.AddSingleton<IRepositoryHelper, RepositoryHelper>();
                services.AddSingleton<ISearchViewModelFactory, SearchViewModelFactory>();
                services.AddSingleton<ISettingsViewModelFactory, SettingsViewModelFactory>();
                services.AddSingleton<ISearchControllerFactory, SearchControllerFactory>();
                services.AddSingleton<IRegexProvider, RegexProvider>();
                services.AddSingleton<IBranchProvider, BranchProvider>();
                services.AddSingleton<IRepositoryFetcher, RepositoryFetcher>();
                return services;
            }
        }
    }
}
