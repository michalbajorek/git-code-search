using GitCodeSearch.ViewModels;
using System.Windows;

namespace GitCodeSearch.Views;

/// <summary>
/// Message boxes of Windows, for the errors which come when there is no main window: before it is created or after it is closed.
/// All the others are shown by <see cref="UserMessages"/>.
/// </summary>
internal sealed class MessageBoxes : IUserMessages
{
    private const string Title = "Git Code Search";

    public void Inform(string message)
        => MessageBox.Show(message, Title, MessageBoxButton.OK, MessageBoxImage.Information);

    public void Warn(string message)
        => MessageBox.Show(message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);

    public void Error(string message)
        => MessageBox.Show(message, Title, MessageBoxButton.OK, MessageBoxImage.Error);

    // No is the default, so that Enter pressed too soon does nothing
    public bool Confirm(string question) =>
        MessageBox.Show(question, Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
}
