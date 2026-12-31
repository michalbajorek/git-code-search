using GitCodeSearch.Model;
using GitCodeSearch.Services;
using GitCodeSearch.Services.Implementations;
using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace GitCodeSearch.Tests;

/// <summary>
/// Creates the view model of the settings window with the dialogs and the shell replaced, and the real branches, fetches and regexes.
/// </summary>
internal static class TestSettingsViewModel
{
    public static SettingsViewModel Create(Settings? settings = null, IDialogService? dialogs = null, IUserMessages? messages = null)
    {
        var service = new TestSettingsService(settings);
        var regexProvider = new RegexProvider(NullLogger<RegexProvider>.Instance);
        var gitProcess = TestData.Git;
        return new SettingsViewModel(NullLogger<SettingsViewModel>.Instance, messages ?? new RecordedMessages(), dialogs ?? new RecordedDialogService(), new RecordedLauncher(),
            new BranchProvider(gitProcess, regexProvider, service.Current), new RepositoryFetcher(gitProcess), regexProvider, service, new RepositoryStatusProvider(gitProcess, NullLogger<RepositoryStatusProvider>.Instance));
    }
}
