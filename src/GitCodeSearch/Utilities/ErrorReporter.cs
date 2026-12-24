using GitCodeSearch.Views;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using System.Windows;

namespace GitCodeSearch.Utilities;

/// <summary>
/// Shows the errors nobody handled, so that one failed action does not close the application.
/// </summary>
internal static class ErrorReporter
{
    private static bool _isShowing;
    private static readonly MessageBoxes _userMessages = new();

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

        if (!dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(() => Show(exception));
            return;
        }

        // an error repeated by every layout pass must not open a pile of message boxes
        if (_isShowing)
            return;

        _isShowing = true;
        try
        {
            _userMessages.Error(exception.Message);
        }
        finally
        {
            _isShowing = false;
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
            // Report shows a message box
            await task
                .ConfigureAwait(true);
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
