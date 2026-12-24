using GitCodeSearch.Services;
using System.Collections.Generic;

namespace GitCodeSearch.Tests;

/// <summary>
/// Opens nothing, only records what would be opened.
/// </summary>
internal sealed class RecordedLauncher : IShellLauncher
{
    public List<string> Opened { get; } = [];

    public void OpenFolderAndSelectItem(string folderPath, string file) => Opened.Add(System.IO.Path.Combine(folderPath, file));

    public void OpenFileInDefaultProgram(string filePath) => Opened.Add(filePath);

    public bool OpenFolderInCursor(string folderPath) => Open(folderPath);

    public bool OpenFolderInWindowsTerminal(string folderPath) => Open(folderPath);

    public void OpenUrlInDefaultBrowser(string url) => Opened.Add(url);

    private bool Open(string folderPath)
    {
        Opened.Add(folderPath);
        return true;
    }
}
