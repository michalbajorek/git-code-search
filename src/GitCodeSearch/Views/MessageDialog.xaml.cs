using GitCodeSearch.Services;
using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;
using System.Runtime.InteropServices;
using System.Windows;

namespace GitCodeSearch.Views;

/// <summary>
/// A message or a question in the look of the application, in place of the message box of Windows.
/// </summary>
internal partial class MessageDialog : Window
{
    private readonly UserMessage _message;
    private readonly IShellLauncher _shellLauncher;

    public MessageDialog(UserMessage message, bool showDetails, IShellLauncher shellLauncher)
    {
        _shellLauncher = shellLauncher;
        InitializeComponent();
        DataContext = _message = message;

        if (message.HasDetails)
            ErrorButtons.Visibility = Visibility.Visible;

        if (message.Kind == MessageKind.Question)
        {
            YesButton.Visibility = Visibility.Visible;
            // the default button, so that Enter pressed too soon does nothing
            CloseButton.Content = "_No";
        }

        if (showDetails)
            ToggleDetails();

        Loaded += (s, e) => CloseButton.Focus();
    }

    private void ToggleDetails()
    {
        bool show = DetailsText.Visibility != Visibility.Visible;
        DetailsText.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        DetailsButton.Content = show ? "Hide details" : "Show details";
    }

    private void DetailsButton_Click(object sender, RoutedEventArgs e) => ToggleDetails();

    private void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            // the details of an error begin with its message
            Clipboard.SetText(_message.Details ?? _message.Text);
        }
        // the clipboard may be held by another application
        catch (ExternalException exception)
        {
            AppLog.For<MessageDialog>().CopyMessageFailed(exception);
        }
    }

    private void OpenLogButton_Click(object sender, RoutedEventArgs e)
        => _shellLauncher.OpenFileInDefaultProgram(AppLog.FilePath);

    private void YesButton_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
