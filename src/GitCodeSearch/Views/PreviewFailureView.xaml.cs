using GitCodeSearch.Services;
using GitCodeSearch.Utilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using System;
using System.Windows;
using System.Windows.Controls;

namespace GitCodeSearch.Views;

/// <summary>
/// Shown in place of the web view of a preview when WebView2 cannot start, which would otherwise leave the pane empty.
/// </summary>
internal partial class PreviewFailureView : UserControl
{
    private const string RuntimeUrl = "https://developer.microsoft.com/microsoft-edge/webview2/";

    public PreviewFailureView() => InitializeComponent();

    /// <summary>
    /// Logs the error and shows it instead of <paramref name="webView"/>.
    /// </summary>
    public void Show(Exception exception, UIElement webView)
    {
        AppLog.For<PreviewFailureView>().PreviewStartFailed(exception);

        Message.Text = Describe(exception);
        DownloadLink.Visibility = exception is WebView2RuntimeNotFoundException ? Visibility.Visible : Visibility.Collapsed;
        // the web view is a window of its own, it would cover the message
        webView.Visibility = Visibility.Collapsed;
        Visibility = Visibility.Visible;
    }

    internal static string Describe(Exception exception) => exception is WebView2RuntimeNotFoundException
        ? "The preview needs the Microsoft Edge WebView2 Runtime, which is not installed. Restart the application after installing it."
        : $"The preview cannot start: {exception.Message}";

    private void Download_Click(object sender, RoutedEventArgs e)
        => App.Services.GetRequiredService<IShellLauncher>().OpenUrlInDefaultBrowser(RuntimeUrl);

    private void OpenLog_Click(object sender, RoutedEventArgs e)
        => App.Services.GetRequiredService<IShellLauncher>().OpenFileInDefaultProgram(AppLog.FilePath);
}
