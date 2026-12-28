using GitCodeSearch.Model;
using GitCodeSearch.Search.Result;
using GitCodeSearch.Services;
using GitCodeSearch.Utilities;
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;

namespace GitCodeSearch.ViewModels;

internal sealed class ResultActions(ISettingsService settings, IUserMessages messages, IShellLauncher launcher, IRepositoryHelper repositoryHelper)
{
    public void Activate(InactiveRepositorySearchResult searchResult)
    {
        searchResult.Repository.Active = true;

        foreach (var repository in settings.Current.Repositories)
        {
            if (string.Equals(repository.Path, searchResult.Repository.Path, StringComparison.OrdinalIgnoreCase))
                repository.Active = true;
        }

        settings.Save(messages);
    }

    public void OpenFile(FileContentSearchResult searchResult)
    {
        launcher.OpenFileInDefaultProgram(searchResult.FullPath);
    }

    public async Task ViewFileInRemoteAsync(FileContentSearchResult searchResult)
    {
        repositoryHelper.OpenRemoteUrl(await searchResult.GetFileRemotePathAsync().ConfigureAwait(true), searchResult.Query.Repository);
    }

    public static void CopyPath(FileContentSearchResult searchResult) => CopyPath(searchResult.FullPath);

    public static void CopyHistoryPath(CodeHistorySearchResult searchResult) => CopyPath(searchResult.FullPath);

    private static void CopyPath(string path)
    {
        try
        {
            Clipboard.SetText(new Uri(path).LocalPath);
        }
        // the clipboard may be held by another application
        catch (Exception e) when (e is ExternalException or UriFormatException)
        {
            AppLog.For<ResultActions>().CopyPathFailed(e);
        }
    }

    public void RevealInExplorer(FileContentSearchResult searchResult)
    {
        var filePath = searchResult.FullPath;

        if (!File.Exists(filePath))
        {
            messages.Warn($"File {filePath} does not exist.");
            return;
        }

        if (Path.GetDirectoryName(filePath) is string directory && Path.GetFileName(filePath) is string fileName)
        {
            launcher.OpenFolderAndSelectItem(directory, fileName);
        }
    }

    public static void CopyHash(CommitMessageSearchResult searchResult)
    {
        Clipboard.SetText(searchResult.Hash);
    }

    public void OpenSolution(FileContentSearchResult searchResult)
    {
        var directory = Directory.GetParent(searchResult.FullPath);
        while (directory != null)
        {
            if (directory.Exists)
            {
                var files = directory.GetFiles("*.sln?");
                if (files.Length != 0)
                {
                    launcher.OpenFileInDefaultProgram(files[0].FullName);
                    return;
                }
            }
            directory = directory.Parent;
        }

        messages.Inform("There is no solution file in the folder of the file or in the folders above it.");
    }

    public async Task ShowCommitAsync(CommitMessageSearchResult searchResult)
    {
        repositoryHelper.OpenRemoteUrl(await searchResult.GetCommitRemotePathAsync().ConfigureAwait(true), searchResult.Query.Repository);
    }

    public async Task ViewHistoryFileInRemoteAsync(CodeHistorySearchResult searchResult)
    {
        repositoryHelper.OpenRemoteUrl(await searchResult.GetFileRemotePathAsync().ConfigureAwait(true), searchResult.Query.Repository);
    }

    public void OpenRepositoryInCursor(Repository repository) =>
        OpenRepositoryIn(repository, launcher.OpenFolderInCursor, "Cursor");

    public void OpenRepositoryInTerminal(Repository repository) =>
        OpenRepositoryIn(repository, launcher.OpenFolderInWindowsTerminal, "Windows Terminal");

    private void OpenRepositoryIn(Repository repository, Func<string, bool> open, string application)
    {
        if (!Directory.Exists(repository.Path))
        {
            messages.Warn($"Directory {repository.Path} does not exist.");
            return;
        }

        if (!open(repository.Path))
        {
            messages.Warn($"{application} could not be started. Make sure it is installed.");
        }
    }
}
