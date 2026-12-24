using GitCodeSearch.Services;
using GitCodeSearch.ViewModels;

namespace GitCodeSearch.Factories;

internal sealed class SettingViewModelFactory(IUserMessages messages, IShellLauncher shellLauncher) : ISettingsViewModelFactory
{
    public SettingsViewModel Create()
    {
        return new SettingsViewModel(messages, shellLauncher);
    }
}
