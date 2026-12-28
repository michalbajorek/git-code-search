using GitCodeSearch.Services.Implementations;
using GitCodeSearch.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace GitCodeSearch.Tests;

/// <summary>
/// Creates the view model of the settings window with the dialogs and the shell replaced, and the real branches, fetches and regexes.
/// </summary>
internal static class TestSettingsViewModel
{
    public static SettingsViewModel Create()
    {
        var regexProvider = new RegexProvider(NullLogger<RegexProvider>.Instance);
        return new SettingsViewModel(new RecordedMessages(), new RecordedLauncher(), new BranchProvider(regexProvider),
            new RepositoryFetcher(), regexProvider);
    }
}
