# Git Code Search

A Windows desktop tool for searching many git repositories at once: file contents, commit messages and the history of the code, on the working tree or on any branch.

It is built for people who work with dozens of repositories side by side and want one place to answer questions like *"where is this setting used?"*, *"which commit mentioned this ticket?"* or *"when was this line added?"* without opening each repository in an IDE.

![Search results with the docked preview](docs/screenshots/search-and-preview.png)

## Features

### Three kinds of search

| Search type | What it finds | Powered by |
|---|---|---|
| **Content** | Lines in files that contain the text | `git grep` |
| **Commits** | Commits whose message contains the text, optionally by author | `git log --grep` |
| **History** | Commits that added or removed the text, file by file | `git log -S` / `-G` |

- **Match case**, **whole word** and **regular expression** options next to the search box.
- **File filter** with patterns such as `*.cs;*.csproj`.
- **Branch** selection shows the working tree, local branches such as `feature/topic (local)`, and remote branches such as `origin/main`. Favourite branches come first.
- A commit search skips repositories without the selected branch, even if a file has the same name as the branch.
- Searches use the repository paths, active selections and options in effect when the search starts. Inactive repositories can still report how many matches they have, and a double click searches them with the same options.

### Results

- Grouped by repository and file, with the match highlighted in every line, including the first line of UTF-8 files with a byte order mark.
- A summary of results, files, repositories and search time, and a filter that narrows the results without running git again. While a search runs, new matches update the filtered count as they arrive.
- Searches buffer a limited number of pending results. All displayed results remain available for navigation and export.
- With tabs enabled, changing the branch, search type, file filter or other search options keeps the previous results in a separate tab. Hover over a tab to see its options. Repeating the same search refreshes its tab. Starting a new search cancels the previous one, and the timer follows the new search.
- When you expand several inactive repositories, their results replace the counts one repository at a time. If the last match has disappeared, the old count is removed.
- File names colored by type; the colors are configurable (see [Settings](#settings)).
- Export to a text file, or to Markdown with links to the remote repository.

### Preview

- A docked [Monaco](https://microsoft.github.io/monaco-editor/) editor shows the selected file and follows the selection; **F8** / **Shift+F8** move from hit to hit.
- Above the file, the blame of the hit: who changed the line last, when, and in which commit, with a link to the commit in the remote repository; a line changed in the working tree shows as not committed yet.
- For code history results, a diff editor shows what the commit changed in the file.

![Code history with the change preview, dark theme](docs/screenshots/code-history-dark.png)

### Actions on a result

Open the file, reveal it in Explorer, open the solution that contains it, view the file or commit in the remote repository, copy the path or hash, and open a repository in Cursor or Windows Terminal.

### Command palette

**Ctrl+Shift+P** (or **F1**) lists every command by name: type a few letters, such as `hp` for *Hide the preview*, and press **Enter**. Besides the commands of the toolbar and their shortcuts it offers the search history, the branches, activating or deactivating a repository, a section of the settings and the theme. The commands used most recently come first.

### Global shortcut

**Ctrl+Alt+F** brings up Git Code Search from any application while it runs, also when it is minimized, with the first line of the clipboard in the search box: copy a name in the editor, press the shortcut and press **Enter**. In a regular expression search the copied text is escaped, so it is found as it is. The shortcut, whether the clipboard is used and whether the search starts at once are set in **Settings** > **Search**.

### Running in the background

Closing the window hides Git Code Search in the notification area, where the global shortcut still works; a click on its icon opens the window again, and **Exit** in the menu of the icon ends it. In the window, **Ctrl+Q**, **Exit** in the command palette or in the menu of the close button (right click) ends it too. It runs once: starting it again brings up the running one. It can also start with Windows, hidden in the notification area. Both are set in **Settings** > **Search**.

### Messages

An error or a warning shows in a bar above the results and does not interrupt the work; it stays until it is closed, while a plain information closes by itself after a few seconds. An unexpected error also has **Details**, with its type and stack trace, which can be copied, and **Open log**. While the settings are open, a message shows in a dialog instead.

### Repository status

The status bar shows when repositories have commits to pull or push or uncommitted changes, with a summary of all repositories. **Fetch all** updates every repository, and an automatic fetch can run in the background. If a fetch fails, hover over **Failed** to see the error message or the exit code if Git gave no message.

## Settings

**Settings** (**Ctrl+,**) has four sections:

- **Repositories**: add all git repositories in a folder, choose the active ones, see their branch, upstream, sync state, local changes and last fetch, and set the automatic fetch interval.
- **Search**: tabs per search, grouping, counting matches in inactive repositories, reporting repositories without the searched branch, the global shortcut and running in the background.
- **Branches**: favourite branches and a regular expression for branches to hide from the branch list.
- **Appearance**: light, dark or system theme, the preview editor theme, and the colors of the file names by extension, with predefined schemes, a palette and the Windows color dialog.

| | |
|---|---|
| ![Repositories settings](docs/screenshots/settings-repositories.png) | ![File colors settings](docs/screenshots/settings-file-colors.png) |

Settings are stored in `%USERPROFILE%\.gitcodesearch`. Errors are logged in `%LOCALAPPDATA%\GitCodeSearch\log.txt`, which stays on your computer; it can hold paths of your repositories and searched text.

## Keyboard shortcuts

| Shortcut | Action |
|---|---|
| **Enter** | Search; on a result, open it (preview, diff or commit) |
| **Ctrl+F** | Go to the search box |
| **Alt+1** / **Alt+2** / **Alt+3** | Search content / commits / history |
| **Alt+C** / **Alt+W** / **Alt+R** | Match case / whole word / regular expression |
| **↑** / **↓**, **F8** / **Shift+F8** | Move through the results, the preview follows |
| **F4** | Show or hide the preview |
| **Esc** | Cancel the search |
| **Ctrl+S** | Save the results |
| **Ctrl+W** | Close the tab |
| **Ctrl+Q** | Exit, also when it runs in the background |
| **Ctrl+,** | Settings |
| **Ctrl+Shift+P**, **F1** | Command palette |
| **Ctrl+Alt+F** | Bring up the window from any application, with the clipboard in the search box (configurable) |

## Requirements

- Windows 10 or 11
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Git](https://git-scm.com/) 2.44 or newer on the `PATH`; with an older version the content search works only in the working tree, not in a branch
- [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/), part of current Windows versions, for the preview

## Building

Building needs the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0), pinned in [global.json](global.json), for C# 15; the application itself still runs on .NET 10. The tests also need the .NET 10 Desktop Runtime.

```powershell
dotnet build GitCodeSearch.slnx -c Release
```

The application is then in `src/GitCodeSearch/bin/Release/net10.0-windows/GitCodeSearch.exe`. Run the tests with:

```powershell
dotnet test GitCodeSearch.slnx
```

## Releasing

The version of a release is its git tag:

```powershell
git tag v1.2.0
git push origin v1.2.0
```

The [release workflow](.github/workflows/release.yml) tests and builds that version and puts the zip into a draft release on GitHub, to be checked and published by hand. A tag such as `v1.2.0-beta.1` makes a pre-release. Any other build has the version `0.0.0-dev`. The log starts with the version and the commit of the build.

## License

MIT, see [LICENSE](LICENSE).
