using GitCodeSearch.Services;
using GitCodeSearch.ViewModels;

namespace GitCodeSearch.Factories.Implementations;

internal sealed class SettingsViewModelFactory(
    IUserMessages messages,
    IDialogService dialogs,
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
        return new SettingsViewModel(messages, dialogs, shellLauncher, branchProvider, repositoryFetcher, regexProvider, settings, repositoryStatusProvider);
    }
}
