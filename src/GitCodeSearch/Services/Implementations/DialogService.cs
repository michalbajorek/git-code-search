using GitCodeSearch.Model;
using GitCodeSearch.ViewModels;
using GitCodeSearch.Views;
using Microsoft.Win32;
using System.Windows;

namespace GitCodeSearch.Services.Implementations;

internal sealed class DialogService(IWindowPlacementManager placementManager, Settings settings) : IDialogService
{
    public bool ShowSettings(SettingsViewModel viewModel)
    {
        var window = new Window
        {
            Owner = Application.Current.MainWindow,
            Content = new SettingsView { DataContext = viewModel },
            Title = "Settings",
            Width = 1000,
            Height = 640,
            MinWidth = 760,
            MinHeight = 480,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };

        placementManager.RestoreSize(window, settings.SettingsWindow);
        window.Closing += (s, e) => settings.SettingsWindow = placementManager.SavePlacement(window) ?? settings.SettingsWindow;

        return window.ShowDialog() == true;
    }

    public string? AskResultsFile()
    {
        var dialog = new SaveFileDialog { Filter = "Text file|*.txt|Markdown with remote links|*.md" };
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FileName : null;
    }

    public string? AskRepositoriesFolder()
    {
        var dialog = new OpenFolderDialog { Title = "Folder with git repositories" };
        // without an owner it opens over the active window, which is the settings window and not the main one
        return dialog.ShowDialog() == true && !string.IsNullOrEmpty(dialog.FolderName) ? dialog.FolderName : null;
    }
}
