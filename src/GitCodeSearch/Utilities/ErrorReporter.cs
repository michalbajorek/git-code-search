using GitCodeSearch.ViewModels;
using GitCodeSearch.Views;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace GitCodeSearch.Utilities;

/// <summary>
/// Shows the errors nobody handled, so that one failed action does not close the application.
/// </summary>
internal static class ErrorReporter
{
    private static bool _isMessageBoxOpen;

    public static void Report(Exception exception)
    {
        exception = Unwrap(exception);

        if (exception is OperationCanceledException)
            return;

        AppLog.For(typeof(ErrorReporter)).UnhandledError(exception);
        Show(exception);
    }

    private static void Show(Exception exception)
    {
        if (Application.Current?.Dispatcher is not { } dispatcher || dispatcher.HasShutdownStarted)
            return;

        // after the input: an error repeated by every layout pass must not keep the user from closing the window
        dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (HasMainWindow())
                App.Services.GetRequiredService<UserMessages>().Error(exception);
            else
                ShowMessageBox(exception);
        });
    }

    /// <summary>
    /// False when the main window could not be created or is already closed: nobody would see its message bar.
    /// </summary>
    private static bool HasMainWindow()
        => Application.Current?.MainWindow is MainWindow window && new WindowInteropHelper(window).Handle != IntPtr.Zero;

    private static void ShowMessageBox(Exception exception)
    {
        // an error which repeats must not open a pile of message boxes
        if (_isMessageBoxOpen)
            return;

        _isMessageBoxOpen = true;
        try
        {
            new MessageBoxes().Error(exception.Message);
        }
        finally
        {
            _isMessageBoxOpen = false;
        }
    }

    /// <summary>
    /// Runs a task nobody waits for, reporting its error instead of losing it.
    /// </summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types",
        Justification = "The last handler of a task nobody waits for: every error is reported, none is lost.")]
    public static async void Forget(this Task task)
    {
        try
        {
            // Report shows the error by the dispatcher, whatever the thread
            await task
                .ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            Report(exception);
        }
    }

    private static Exception Unwrap(Exception exception)
    {
        while (exception is AggregateException { InnerExceptions.Count: 1 } aggregate)
            exception = aggregate.InnerExceptions[0];

        return exception;
    }
}
