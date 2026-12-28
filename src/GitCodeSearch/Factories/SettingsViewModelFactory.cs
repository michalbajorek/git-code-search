using GitCodeSearch.Services;
using GitCodeSearch.ViewModels;

namespace GitCodeSearch.Factories;

internal sealed class SettingsViewModelFactory(
    IUserMessages messages,
    IShellLauncher shellLauncher,
    IBranchProvider branchProvider,
    IRepositoryFetcher repositoryFetcher,
    IRegexProvider regexProvider
    ) : ISettingsViewModelFactory
{
    public SettingsViewModel Create()
    {
        return new SettingsViewModel(messages, shellLauncher, branchProvider, repositoryFetcher, regexProvider);
    }
}
