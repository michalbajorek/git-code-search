using System;
using System.Windows;

namespace GitCodeSearch.ViewModels;

/// <summary>
/// Shows the messages in the bar of the main window, which does not interrupt the work; a question, and a message
/// while the settings are open, in a dialog.
/// </summary>
internal sealed class UserMessages(MessageBarViewModel messageBar, IMessageDialogs dialogs) : IUserMessages
{
    public void Inform(string message) => Show(new UserMessage(MessageKind.Information, message));

    public void Warn(string message) => Show(new UserMessage(MessageKind.Warning, message));

    public void Error(string message) => Show(new UserMessage(MessageKind.Error, message));

    /// <summary>
    /// Shows an error nobody handled, with its stack trace in the details.
    /// </summary>
    public void Error(Exception exception) => Show(new UserMessage(MessageKind.Error, exception.Message, exception.ToString()));

    public bool Confirm(string question)
    {
        bool answer = false;
        RunOnUIThread(() => answer = dialogs.Ask(question));
        return answer;
    }

    private void Show(UserMessage message) => RunOnUIThread(() =>
    {
        if (dialogs.IsMessageBarBlocked)
            dialogs.Show(message);
        else
            messageBar.Show(message);
    });

    /// <summary>
    /// A message box could be shown from any thread, so the callers may be on another one.
    /// </summary>
    private static void RunOnUIThread(Action action)
    {
        // there is no application in a test
        if (Application.Current?.Dispatcher is { } dispatcher && !dispatcher.CheckAccess())
            dispatcher.Invoke(action);
        else
            action();
    }
}
