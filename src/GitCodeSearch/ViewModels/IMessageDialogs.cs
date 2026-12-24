namespace GitCodeSearch.ViewModels;

/// <summary>
/// The dialog of a message, for what the message bar of the main window cannot show.
/// </summary>
internal interface IMessageDialogs
{
    /// <summary>
    /// A dialog, such as the settings, is over the main window: it disables the window, so the message bar could not be used.
    /// </summary>
    bool IsMessageBarBlocked { get; }

    /// <summary>
    /// Shows the message and waits until it is closed.
    /// </summary>
    void Show(UserMessage message, bool showDetails = false);

    /// <summary>
    /// Asks a yes or no question; true only for yes.
    /// </summary>
    bool Ask(string question);
}
