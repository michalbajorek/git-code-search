using GitCodeSearch.Factories;
using GitCodeSearch.Factories.Implementations;
using GitCodeSearch.Git;
using GitCodeSearch.Git.Implementations;
using GitCodeSearch.Services.Implementations;
using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;
using GitCodeSearch.Views;
using Microsoft.Extensions.DependencyInjection;
using System;

namespace GitCodeSearch.Services
{
    internal static class ServiceCollectionExtensions
    {
        extension(IServiceCollection services)
        {
            public IServiceCollection AddGitCodeSearchServices()
            {
                services.AddSingleton<ISettingsService, SettingsManager>();
                services.AddSingleton(provider => provider.GetRequiredService<ISettingsService>().Current);
                services.AddSingleton<IWindowPlacementManager, WindowPlacementManager>();
                services.AddSingleton<IDialogService, DialogService>();
                services.AddSingleton<MainWindow>();
                services.AddSingleton<MainViewModel>();
                services.AddSingleton<IPreviewHost>(provider => provider.GetRequiredService<MainViewModel>());
                // The main view model hosts previews and also needs the search factory during construction.
                services.AddSingleton<Func<IPreviewHost>>(provider => provider.GetRequiredService<IPreviewHost>);
                services.AddSingleton<IMessageDialogs, MessageDialogs>();
                services.AddSingleton<MessageBarViewModel>();
                services.AddSingleton<UserMessages>();
                services.AddSingleton<IUserMessages>(provider => provider.GetRequiredService<UserMessages>());
                services.AddSingleton<IShellLauncher, ShellLauncher>();
                services.AddSingleton<IRepositoryHelper, RepositoryHelper>();
                services.AddSingleton<ResultActions>();
                services.AddSingleton<SearchExporter>();
                services.AddSingleton<ISearchViewModelFactory, SearchViewModelFactory>();
                services.AddSingleton<ISettingsViewModelFactory, SettingsViewModelFactory>();
                services.AddSingleton<ISearchControllerFactory, SearchControllerFactory>();
                services.AddSingleton<IRegexProvider, RegexProvider>();
                services.AddSingleton<IBranchProvider, BranchProvider>();
                services.AddSingleton<IRemoteRepositoryProvider, RemoteRepositoryProvider>();
                services.AddSingleton<IFileContentProvider, FileContentProvider>();
                services.AddSingleton<IBlameProvider, BlameProvider>();
                services.AddSingleton<IRepositoryFetcher, RepositoryFetcher>();
                services.AddSingleton<IGitProcess, GitProcess>();
                services.AddSingleton<IRepositoryStatusProvider, RepositoryStatusProvider>();
                services.AddTransient<SettingsViewModel>();
                return services;
            }
        }
    }
}
