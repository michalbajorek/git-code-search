namespace GitCodeSearch.ViewModels;

/// <summary>
/// Tells the user something and waits until it is read. The view models use it rather than a message box, so the tests can answer.
/// </summary>
internal interface IUserMessages
{
    void Inform(string message);

    /// <summary>
    /// Something the user asked for could not be done.
    /// </summary>
    void Warn(string message);

    /// <summary>
    /// Reports an error message.
    /// </summary>
    void Error(string message);

    /// <summary>
    /// Asks a yes or no question; true only for yes.
    /// </summary>
    bool Confirm(string question);
}
