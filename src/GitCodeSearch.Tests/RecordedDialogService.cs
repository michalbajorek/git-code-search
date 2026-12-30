using GitCodeSearch.Services;
using GitCodeSearch.ViewModels;
using System;

namespace GitCodeSearch.Tests;

/// <summary>
/// Opens no window: answers as the user would, and counts how often it was asked.
/// </summary>
internal sealed class RecordedDialogService : IDialogService
{
    /// <summary>
    /// What the user does in the settings window; true accepts it.
    /// </summary>
    public Func<SettingsViewModel, bool> OnSettings { get; init; } = _ => false;
    public string? ResultsFile { get; init; }
    public string? RepositoriesFolder { get; init; }
    public int Asked { get; private set; }

    public bool ShowSettings(SettingsViewModel viewModel)
    {
        Asked++;
        return OnSettings(viewModel);
    }

    public string? AskResultsFile()
    {
        Asked++;
        return ResultsFile;
    }

    public string? AskRepositoriesFolder()
    {
        Asked++;
        return RepositoriesFolder;
    }
}
