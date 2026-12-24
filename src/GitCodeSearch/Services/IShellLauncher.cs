namespace GitCodeSearch.Services;

internal interface IShellLauncher
{
    void OpenFolderAndSelectItem(string folderPath, string file);
    void OpenFileInDefaultProgram(string filePath);
    bool OpenFolderInCursor(string folderPath);
    bool OpenFolderInWindowsTerminal(string folderPath);
    void OpenUrlInDefaultBrowser(string url);
}
