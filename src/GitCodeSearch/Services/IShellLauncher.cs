namespace GitCodeSearch.Services;

/// <summary>
/// Opens files, folders and pages in other programs. A program which cannot be started is written to the log and never throws;
/// the methods which return a value also tell the caller.
/// </summary>
internal interface IShellLauncher
{
    /// <summary>
    /// Opens the folder in Explorer with the file selected. When the file is not found, the folder itself is selected in its parent folder.
    /// </summary>
    /// <param name="file">The name of a file in the folder.</param>
    void OpenFolderAndSelectItem(string folderPath, string file);

    /// <summary>
    /// Opens the file in the program Windows has for its type; a folder opens in Explorer.
    /// </summary>
    /// <param name="filePath">The full path, also with the slashes of git.</param>
    void OpenFileInDefaultProgram(string filePath);

    /// <summary>
    /// Opens the folder in Cursor.
    /// </summary>
    /// <returns>False when Cursor is not found or cannot be started.</returns>
    bool OpenFolderInCursor(string folderPath);

    /// <summary>
    /// Opens Windows Terminal in the folder.
    /// </summary>
    /// <returns>False when Windows Terminal cannot be started, most likely because it is not installed.</returns>
    bool OpenFolderInWindowsTerminal(string folderPath);

    /// <summary>
    /// Opens the page in the default browser.
    /// </summary>
    void OpenUrlInDefaultBrowser(string url);
}
