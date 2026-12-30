using GitCodeSearch.Services;
using GitCodeSearch.ViewModels;
using System.Linq;
using System.Windows;

namespace GitCodeSearch.Views;

/// <summary>
/// Opens <see cref="MessageDialog"/> over the window the user works in.
/// </summary>
internal sealed class MessageDialogs(IShellLauncher shellLauncher) : IMessageDialogs
{
    /// <summary>
    /// Not while a message is already open: the next ones wait in the bar, an error which repeats must not open a pile of dialogs.
    /// </summary>
    public bool IsMessageBarBlocked =>
        FindOpenDialog() != null && !Application.Current.Windows.OfType<MessageDialog>().Any(w => w.IsVisible);

    public void Show(UserMessage message, bool showDetails = false) => Open(message, showDetails);

    public bool Ask(string question) => Open(new UserMessage(MessageKind.Question, question), showDetails: false);

    private bool Open(UserMessage message, bool showDetails)
    {
        var dialog = new MessageDialog(message, showDetails, shellLauncher);

        if ((FindOpenDialog() ?? Application.Current.MainWindow) is { IsVisible: true } owner)
        {
            dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        return dialog.ShowDialog() == true;
    }

    /// <summary>
    /// The topmost dialog over the main window, e.g. the settings or the question they ask.
    /// </summary>
    private static Window? FindOpenDialog()
    {
        Window? found = null;
        var window = Application.Current?.MainWindow;
        while (window?.OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible) is { } owned)
            found = window = owned;

        return found;
    }
}
