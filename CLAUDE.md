# Git Code Search

A WPF desktop application for Windows which searches many git repositories at once by running `git grep` and `git log`. What it does for the user is in `README.md`; read it only when a task concerns the described behavior.

## Commands

Run from the root of the repository:

```powershell
dotnet build GitCodeSearch.slnx -v q -nologo
dotnet test GitCodeSearch.slnx -v q -nologo --filter "FullyQualifiedName~FuzzyMatcherTests"
dotnet test GitCodeSearch.slnx -v q -nologo
```

- While working, run the test classes of the changed code; run all tests (about 25 s) once before finishing. Add `--no-build` right after a build.
- The build has no warnings although `AnalysisMode` is `all`; keep it so.
- The SDK is .NET 11 (`global.json`) for C# 15, the target is `net10.0-windows`. Do not raise the target to match the SDK.

## Map of the code

`src/GitCodeSearch`:

- `App.xaml.cs`: startup, single instance, generic host. Services are registered in `Services/ServiceCollectionExtensions.cs`.
- `Search/SearchEngine.cs`: searches the repositories in parallel and adds the results in order. Each kind of search has a provider in `Search/Provider` (git arguments and parsing of the output) and results in `Search/Result`.
- `Utilities/GitProcess.cs`: the only place which starts git. `Model/Repository.cs`: a repository; the git operations on it are services in `Services`, e.g. `IFileContentProvider`, `IBlameProvider`, `IRemoteRepositoryProvider`.
- `ViewModels/MainViewModel.cs`: the main window; `SearchController`: the tabs; `SearchViewModel`: one search and its results; `PreviewViewModel` and `DiffPreviewViewModel`: the preview; `SettingsViewModel`: the settings window.
- `Model/Settings.cs` with the static `Settings.Current`, read and written by `Utilities/SettingsManager.cs`.
- `ViewModels/UserMessages.cs`: shows a message in the bar of the main window (`MessageBarViewModel`) or, for a question and over the settings, in `Views/MessageDialog.xaml`. `Utilities/ErrorReporter.cs` reports the unhandled errors there.
- `Views`, `Styles`, `Themes`: XAML. `Utilities/ThemeManager.cs` switches the theme and the accent.
- `Monaco/index.html` and `Monaco/diff.html`: the pages of the preview in WebView2. `Monaco/min` is the bundled editor, 12 MB of minified code: never read, search or edit it.

`src/GitCodeSearch.Tests`: xUnit, one class per tested class. `docs/plans`: plans in Polish, not implemented yet.

## Conventions

- Names, comments, texts of the interface and commit messages are in English.
- Private fields are `_camelCase`, also static readonly ones; private constants are `PascalCase`.
- New files use file-scoped namespaces; `Nullable` is enabled; types are `internal` unless they must be public. Files have CRLF line ends.
- Newer C# is welcome where the code uses it already: the `field` keyword, primary constructors, collection expressions, `extension` blocks.
- Comments tell why, not what, in plain sentences.
- Await with an explicit `ConfigureAwait`: `true` where the UI thread is needed after it, `false` elsewhere. A task nobody waits for ends with `.Forget()`, which reports its error.
- View models show messages through `IUserMessages` and open files, folders and pages through `IShellLauncher` or `IRepositoryHelper`, never directly, so that tests can replace them.
- Log messages are methods of `Utilities/LogMessages.cs`; P/Invoke declarations are in `Utilities/NativeMethods.cs`.

## Tests

- `TemporaryGitRepository` gives a real git repository, `TestData` the queries, `RecordedMessages` and `RecordedLauncher` replace the dialogs and the shell.
- A test which replaces `Settings.Current` has `[Collection(nameof(SettingsCollection))]` and restores the original.
- A new member of `Settings` also needs `SettingsViewModel.CopyTo` and an entry in `SettingsWindowTests`, or it is not saved.

## Pitfalls

- Closing the window only hides the application, and it runs once: a copy left in the notification area locks the files of the build and takes over a new start. It may be the user's own copy, so ask before ending one you did not start.
- The application started from a build uses the real settings of the user, `%USERPROFILE%\.gitcodesearch`, and saves them on exit. Do not change them in a manual test without asking.
- The log is `%LOCALAPPDATA%\GitCodeSearch\log.txt`.
- `git grep` returns lines in the encoding of each file, so its output is read as bytes and decoded by `TextDecoding`.

## Changes

- A change the user can see also updates `README.md`: features, shortcuts, settings.
- Commit subjects are in the imperative without a prefix or a final period, e.g. `Search four repositories at once`. The body tells why, wrapped at about 72 characters.
