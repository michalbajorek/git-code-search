using GitCodeSearch.ViewModels;

namespace GitCodeSearch.Services;

/// <summary>
/// Opens the windows of the main view model over the main window, and waits until they are closed.
/// Messages and questions are shown by <see cref="IUserMessages"/>.
/// </summary>
internal interface IDialogService
{
    /// <returns>True when the user accepted the settings; applying them is left to the caller.</returns>
    bool ShowSettings(SettingsViewModel viewModel);

    /// <summary>
    /// Asks where to save the results of a search. The extension of the file tells the format, text or Markdown.
    /// </summary>
    /// <returns>Null when the user cancelled.</returns>
    string? AskResultsFile();
}
