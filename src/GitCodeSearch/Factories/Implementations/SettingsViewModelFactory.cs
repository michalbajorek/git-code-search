using GitCodeSearch.Services;
using GitCodeSearch.ViewModels;

namespace GitCodeSearch.Factories.Implementations;

internal sealed class SettingsViewModelFactory(
    IUserMessages messages,
    IShellLauncher shellLauncher,
    IBranchProvider branchProvider,
    IRepositoryFetcher repositoryFetcher,
    ISettingsService settings,
    IRegexProvider regexProvider,
    IRepositoryStatusProvider repositoryStatusProvider
    ) : ISettingsViewModelFactory
{
    public SettingsViewModel Create()
    {
        return new SettingsViewModel(messages, shellLauncher, branchProvider, repositoryFetcher, regexProvider, settings, repositoryStatusProvider);
    }
}
