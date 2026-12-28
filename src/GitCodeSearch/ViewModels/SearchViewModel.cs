using GitCodeSearch.Model;
using GitCodeSearch.Search;
using GitCodeSearch.Search.Result;
using GitCodeSearch.Services;
using GitCodeSearch.Utilities;
using GitCodeSearch.Views;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using static GitCodeSearch.Utilities.TextFormat;

namespace GitCodeSearch.ViewModels;

internal class SearchViewModel : ViewModelBase, IDisposable
{
    /// <summary>
    /// Previews load asynchronously, only the latest request (of any tab) may reach the pane; it cancels the ones before.
    /// </summary>
    private static readonly LatestRequest _previewRequests = new();

    private readonly IPreviewHost _previewHost;
    private readonly IUserMessages _messages;
    private readonly IShellLauncher _shellLauncher;
    private readonly IRepositoryHelper _repositoryHelper;

    public SearchViewModel(string searchText, string author, Action<Repository?> onRepositorySearch,
        IPreviewHost previewHost,
        IUserMessages messages,
        IShellLauncher shellLauncher,
        IRepositoryHelper repositoryHelper)
    {
        OnRepositorySearch = onRepositorySearch;
        _previewHost = previewHost;
        _messages = messages;
        _shellLauncher = shellLauncher;
        _repositoryHelper = repositoryHelper;
        Initialize(searchText, author);

        ShowPreviewCommand = new RelayCommand<FileContentSearchResult>(ShowPreviewAsync);
        OpenFileCommand = new RelayCommand<FileContentSearchResult>(OpenFile);
        ViewFileInRemoteCommand = new RelayCommand<FileContentSearchResult>(ViewFileInRemoteAsync);
        CopyPathCommand = new RelayCommand<FileContentSearchResult>(CopyPath);
        RevealInExplorerCommand = new RelayCommand<FileContentSearchResult>(RevealInExplorer);
        CopyHashCommand = new RelayCommand<CommitMessageSearchResult>(CopyHash);
        OpenSolutionCommand = new RelayCommand<FileContentSearchResult>(OpenSolution);
        SearchRepositoryCommand = new RelayCommand<InactiveRepositorySearchResult>(SearchRepositoryAsync);
        ShowCommitCommand = new RelayCommand<CommitMessageSearchResult>(ShowCommitAsync);
        ActivateRepositoryCommand = new RelayCommand<InactiveRepositorySearchResult>(ActivateRepositoryAsync);
        ShowDiffCommand = new RelayCommand<CodeHistorySearchResult>(ShowDiffAsync);
        ViewHistoryFileInRemoteCommand = new RelayCommand<CodeHistorySearchResult>(ViewHistoryFileInRemoteAsync);
        CopyHistoryPathCommand = new RelayCommand<CodeHistorySearchResult>(CopyHistoryPath);
        OpenRepositoryInCursorCommand = new RelayCommand<Repository>(OpenRepositoryInCursor);
        OpenRepositoryInTerminalCommand = new RelayCommand<Repository>(OpenRepositoryInTerminal);

        Results.CollectionChanged += (s, e) =>
        {
            _counts.Apply(e, Results);
            // before the view, which gets the list in UpdateGrouping and so handles its changes after this
            _order.Apply(e, Results);
            ScheduleSummaryUpdate();
        };
        UpdateGrouping();
    }

    #region Grouping

    private bool _isGrouped;

    private readonly ResultOrder _order = new();

    /// <summary>
    /// Grouping is a setting of all tabs; a tab applies a change made in another tab when it is shown (<see cref="UpdateGrouping"/>).
    /// </summary>
    public bool IsGrouped
    {
        get => _isGrouped;
        set
        {
            Settings.Current.GroupResults = value;
            UpdateGrouping();
        }
    }

    public void UpdateGrouping()
    {
        bool grouped = Settings.Current.GroupResults;
        var view = (ListCollectionView)CollectionViewSource.GetDefaultView(Results);
        var groupDescriptions = view.GroupDescriptions;

        if (grouped != groupDescriptions.Count > 0)
        {
            using var refresh = view.DeferRefresh();
            groupDescriptions.Clear();
            view.CustomSort = grouped ? _order : null;

            if (grouped)
            {
                groupDescriptions.Add(new RepositoryGroupDescription());
                groupDescriptions.Add(new FileGroupDescription());
            }
        }

        _isGrouped = grouped;
        RaisePropertyChanged(nameof(IsGrouped));
    }

    #endregion

    #region Summary, filter and empty state

    private bool _summaryScheduled;
    private Stopwatch _searchStopwatch = new();
    private readonly SemaphoreSlim _repositorySearch = new(1, 1);

    public bool IsSearching
    {
        get;
        private set => SetField(ref field, value);
    }

    public bool HasSearched
    {
        get;
        private set => SetField(ref field, value);
    }

    public string Summary
    {
        get;
        private set => SetField(ref field, value);
    } = string.Empty;

    /// <summary>
    /// Lines of files and commits, shown on the tab; the same number as in <see cref="Summary"/>,
    /// without the messages such as errors or inactive repositories, which <see cref="Results"/> also holds.
    /// </summary>
    public int HitCount
    {
        get;
        private set => SetField(ref field, value);
    }

    public bool IsEmptyStateVisible
    {
        get;
        private set => SetField(ref field, value);
    }

    public string EmptyStateText
    {
        get;
        private set => SetField(ref field, value);
    } = string.Empty;

    /// <summary>
    /// Narrows the shown results without running git again.
    /// </summary>
    public string ResultFilter
    {
        get;
        set
        {
            SetField(ref field, value);
            CollectionViewSource.GetDefaultView(Results).Filter = string.IsNullOrEmpty(value) ? null : item => MatchesFilter(item, value);
            UpdateSummary();
        }
    } = string.Empty;

    private static bool MatchesFilter(object item, string filter) =>
        item.ToString()?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>
    /// Results arrive one by one, the summary is counted once per batch.
    /// </summary>
    private void ScheduleSummaryUpdate()
    {
        if (_summaryScheduled || Application.Current?.Dispatcher is not { } dispatcher)
            return;

        _summaryScheduled = true;
        dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _summaryScheduled = false;
            UpdateSummary();
        });
    }

    /// <summary>
    /// Kept up to date by every change of <see cref="Results"/>, see <see cref="ResultCounts"/>.
    /// </summary>
    private readonly ResultCounts _counts = new();

    private void UpdateSummary()
    {
        int hits = _counts.Hits;
        HitCount = hits;
        // only a filter needs to look at every result, it is used on the results of a search rather than while it runs
        int shown = string.IsNullOrEmpty(ResultFilter) ? hits : Results.Count(r => ResultCounts.IsHit(r) && MatchesFilter(r, ResultFilter));
        int files = _counts.Files;
        int repositories = _counts.Repositories;

        string count = shown == hits ? Plural(hits, "result") : $"{shown} of {Plural(hits, "result")}";
        string where = files > 0 ? $" in {Plural(files, "file")}" : string.Empty;
        string summary = $"{count}{where} · {Plural(repositories, "repository", "repositories")}";
        string time = IsSearching ? " · searching…" : HasSearched ? $" · {_searchStopwatch.Elapsed.TotalSeconds:0.0} s" : string.Empty;
        Summary = HasSearched ? summary + time : string.Empty;

        IsEmptyStateVisible = HasSearched && !IsSearching && shown == 0;
        EmptyStateText = !string.IsNullOrEmpty(ResultFilter) && hits > 0
            ? $"No results match the filter \"{ResultFilter}\"."
            : Results.Count > 0
                ? "No results in the active repositories, see the messages below."
                : $"No results for \"{Search}\".\nTry turning off Aa (match case) or ab (whole word), or widening the file filter.";
    }

    #endregion

    /// <summary>
    /// Cancelled when the results are cleared: a search of an inactive repository inserts its results
    /// at the position of the placeholder, which no longer exists then.
    /// </summary>
    private CancellationTokenSource _resultsCts = new();

    [MemberNotNull(nameof(SearchEngine), nameof(Options))]
    public void Initialize(string searchText, string author)
    {
        _resultsCts.Cancel();
        _resultsCts = new CancellationTokenSource();

        Search = searchText;
        Author = author;
        Results.Clear();
        Options = SearchOptions.From(Settings.Current);
        RaisePropertyChanged(nameof(TabDetails));
        SearchEngine = new SearchEngine(Search, Author, Options, [.. Settings.Current.Repositories], Results, OnRepositorySearch);
        if (!string.IsNullOrEmpty(ResultFilter))
            ResultFilter = string.Empty;
    }

    /// <summary>
    /// Stops the search and the searches of inactive repositories running in the tab, when it is closed.
    /// </summary>
    public void Close() => _resultsCts.Cancel();

    /// <summary>
    /// Cancelled when the tab is closed or its results are cleared.
    /// </summary>
    internal CancellationToken ResultsToken => _resultsCts.Token;

    /// <summary>
    /// A token cancelled also when the tab is closed or its results are cleared, for work which fills the results.
    /// </summary>
    private CancellationTokenSource LinkToResults(CancellationToken cancellationToken) =>
        CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _resultsCts.Token);

    private SearchEngine SearchEngine { get; set; }
    internal SearchOptions Options { get; private set; }

    public string TabDetails
    {
        get
        {
            List<string> details = [Search, Options.SearchType.GetDescription(), Options.Branch.ToString()];
            if (Options.SearchType != SearchType.FileContent && Author.Length > 0)
                details.Add($"Author: {Author}");
            if (Options.SearchType != SearchType.CommitMessage)
                details.Add(Options.Pattern.ToString());
            if (Options.IsCaseSensitive)
                details.Add("Match case");
            if (Options.IsRegex)
                details.Add("Regular expression");
            if (Options.IsWholeWord && Options.SearchType == SearchType.FileContent)
                details.Add("Whole word");
            return string.Join(" · ", details.Where(d => d.Length > 0));
        }
    }

    public string Search
    {
        get;
        set => SetField(ref field, value);
    } = string.Empty;

    public string Author
    {
        get;
        set => SetField(ref field, value);
    } = string.Empty;

    public ObservableCollection<ISearchResult> Results
    {
        get;
        set => SetField(ref field, value);
    } = [];

    public Visibility TabVisibility
    {
        get;
        set => SetField(ref field, value);
    } = Settings.Current.UseTabs ? Visibility.Visible : Visibility.Collapsed;

    public ICommand ShowPreviewCommand { get; }
    public ICommand OpenFileCommand { get; }
    public ICommand ViewFileInRemoteCommand { get; }
    public ICommand CopyPathCommand { get; }
    public ICommand RevealInExplorerCommand { get; }
    public ICommand CopyHashCommand { get; }
    public ICommand OpenSolutionCommand { get; }
    public ICommand SearchRepositoryCommand { get; }
    public ICommand ShowCommitCommand { get; }
    public ICommand ActivateRepositoryCommand { get; }
    public ICommand ShowDiffCommand { get; }
    public ICommand ViewHistoryFileInRemoteCommand { get; }
    public ICommand CopyHistoryPathCommand { get; }
    public ICommand OpenRepositoryInCursorCommand { get; }
    public ICommand OpenRepositoryInTerminalCommand { get; }

    public Action<Repository?> OnRepositorySearch { get; internal set; }

    /// <summary>
    /// Raised by the preview to move from its result to the next (1) or previous (-1) result in display order.
    /// </summary>
    public event Action<ISearchResult, int>? AdjacentResultRequested;

    public Task SearchAsync(CancellationToken cancellationToken) => RunSearchAsync(SearchEngine.SearchAsync, cancellationToken);

    internal async Task RunSearchAsync(Func<CancellationToken, Task> search, CancellationToken cancellationToken)
    {
        HasSearched = true;
        IsSearching = true;
        var stopwatch = _searchStopwatch = Stopwatch.StartNew();
        UpdateSummary();

        try
        {
            // also stopped when the tab is closed or used for the next search
            using var cts = LinkToResults(cancellationToken);
            await search(cts.Token)
                .ConfigureAwait(true);
        }
        finally
        {
            stopwatch.Stop();
            // The tab may already be timing another search while this one finishes cancelling.
            if (_searchStopwatch == stopwatch)
            {
                IsSearching = false;
                UpdateSummary();
            }
        }
    }

    /// <summary>
    /// Runs the default (double click) action of the result.
    /// </summary>
    public void OpenResult(ISearchResult result)
    {
        ICommand? command = result switch
        {
            FileContentSearchResult => ShowPreviewCommand,
            CodeHistorySearchResult => ShowDiffCommand,
            CommitMessageSearchResult => ShowCommitCommand,
            InactiveRepositorySearchResult => SearchRepositoryCommand,
            _ => null
        };

        if (command?.CanExecute(result) == true)
            command.Execute(result);
    }

    /// <summary>
    /// Shows the selected result in the preview pane when the pane is open; results without a preview empty it.
    /// Not a command: a command cannot run again while it runs, so a quick selection change would be lost.
    /// </summary>
    public async void UpdatePreview(ISearchResult? result)
    {
        if (!_previewHost.IsPreviewVisible)
            return;

        try
        {
            await ShowPreviewInternalAsync(result, reveal: false, CancellationToken.None)
                .ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // a newer selection cancels the preview
        }
        catch (Exception e) when (GitProcess.IsGitFailure(e))
        {
            AppLog.For<SearchViewModel>().LoadPreviewFailed(e);
        }
    }

    private async Task ShowPreviewInternalAsync(ISearchResult? result, bool reveal, CancellationToken cancellationToken)
    {
        // a quick selection change stops the git show of the result left behind
        var request = _previewRequests.Start(cancellationToken);

        PreviewViewModelBase? preview = result switch
        {
            FileContentSearchResult fileResult => await CreateFilePreviewAsync(fileResult, request).ConfigureAwait(true),
            CodeHistorySearchResult historyResult => await CreateDiffPreviewAsync(historyResult, request).ConfigureAwait(true),
            _ => null
        };

        // a newer request cancels this one
        if (!request.IsCancellationRequested)
            _previewHost.ShowPreview(preview, reveal);
    }

    private async Task<PreviewViewModel> CreateFilePreviewAsync(FileContentSearchResult searchResult, CancellationToken cancellationToken)
    {
        var hits = Results.OfType<FileContentSearchResult>()
            .Where(r => r.Query == searchResult.Query && r.Path == searchResult.Path)
            .OrderBy(r => r.Line)
            .ToList();

        void navigate(int direction) => AdjacentResultRequested?.Invoke(searchResult, direction);

        var previous = _previewHost.FilePreview is PreviewViewModel file && file.SharesContentWith(searchResult) ? file : null;
        string content = previous != null
            ? previous.Content
            : await searchResult.GetFileContentAsync(cancellationToken)
                .ConfigureAwait(true);

        // moving to another hit in the same file keeps the blame bar, dimmed, until the blame of the new hit comes in
        var preview = new PreviewViewModel(searchResult, content, hits, navigate, _messages, _repositoryHelper, previous?.Blame);
        // the preview is shown at once, the blame comes in when git has read it; a newer request cancels it
        preview.LoadBlameAsync(cancellationToken).Forget();
        return preview;
    }

    private static async Task<DiffPreviewViewModel> CreateDiffPreviewAsync(CodeHistorySearchResult searchResult, CancellationToken cancellationToken)
    {
        var (original, modified) = await searchResult.GetFileChangeAsync(cancellationToken)
            .ConfigureAwait(true);
        return new DiffPreviewViewModel(searchResult, original, modified);
    }

    private Task ShowPreviewAsync(FileContentSearchResult searchResult, CancellationToken cancellationToken) =>
        ShowPreviewInternalAsync(searchResult, reveal: true, cancellationToken);

    private void OpenFile(FileContentSearchResult searchResult)
    {
        _shellLauncher.OpenFileInDefaultProgram(searchResult.FullPath);
    }

    private async Task ViewFileInRemoteAsync(FileContentSearchResult searchResult)
    {
        _repositoryHelper.OpenRemoteUrl(await searchResult.GetFileRemotePathAsync().ConfigureAwait(true), searchResult.Query.Repository);
    }

    /// <summary>
    /// Saves the results as text or, by the extension of the file, as Markdown; tells why when the file cannot be written.
    /// </summary>
    internal async Task SaveResultsAsync(string fileName)
    {
        try
        {
            // a search may go on meanwhile
            List<ISearchResult> results = [.. Results];

            if (string.Equals(Path.GetExtension(fileName), ".md", StringComparison.OrdinalIgnoreCase))
            {
                // true also inside: the outer await would capture no context on the thread pool
                await File.WriteAllTextAsync(fileName, await MarkdownExporter.ExportAsync(Search, Author, results).ConfigureAwait(true))
                    .ConfigureAwait(true);
            }
            else
            {
                await File.WriteAllLinesAsync(fileName, results.Select(r => r.ToString() ?? string.Empty))
                    .ConfigureAwait(true);
            }
        }
        // any other error (e.g. of git, for the remote links) is reported by the command
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
        {
            AppLog.For<SearchViewModel>().SaveResultsFailed(fileName, e);
            _messages.Warn($"The results could not be saved to {fileName}.\n\n{e.Message}");
        }
    }

    private void CopyPath(FileContentSearchResult searchResult)
    {
        try
        {
            Clipboard.SetText(new Uri(searchResult.FullPath).LocalPath);
        }
        // the clipboard may be held by another application
        catch (Exception e) when (e is ExternalException or UriFormatException)
        {
            AppLog.For<SearchViewModel>().CopyPathFailed(e);
        }
    }

    private void RevealInExplorer(FileContentSearchResult searchResult)
    {
        var filePath = searchResult.FullPath;

        if (!File.Exists(filePath))
        {
            _messages.Warn($"File {filePath} does not exist.");
            return;
        }

        if (Path.GetDirectoryName(filePath) is string directory && Path.GetFileName(filePath) is string fileName)
        {
            _shellLauncher.OpenFolderAndSelectItem(directory, fileName);
        }
    }

    private void CopyHash(CommitMessageSearchResult searchResult)
    {
        Clipboard.SetText(searchResult.Hash);
    }

    private void OpenSolution(FileContentSearchResult searchResult)
    {
        var directory = Directory.GetParent(searchResult.FullPath);
        while (directory != null)
        {
            if (directory.Exists)
            {
                var files = directory.GetFiles("*.sln?");
                if (files.Length != 0)
                {
                    _shellLauncher.OpenFileInDefaultProgram(files[0].FullName);
                    return;
                }
            }
            directory = directory.Parent;
        }

        _messages.Inform("There is no solution file in the folder of the file or in the folders above it.");
    }

    private async Task ShowCommitAsync(CommitMessageSearchResult searchResult)
    {
        _repositoryHelper.OpenRemoteUrl(await searchResult.GetCommitRemotePathAsync().ConfigureAwait(true), searchResult.Query.Repository);
    }

    private Task ShowDiffAsync(CodeHistorySearchResult searchResult, CancellationToken cancellationToken) =>
        ShowPreviewInternalAsync(searchResult, reveal: true, cancellationToken);

    private async Task ViewHistoryFileInRemoteAsync(CodeHistorySearchResult searchResult)
    {
        _repositoryHelper.OpenRemoteUrl(await searchResult.GetFileRemotePathAsync().ConfigureAwait(true), searchResult.Query.Repository);
    }

    private void CopyHistoryPath(CodeHistorySearchResult searchResult)
    {
        try
        {
            Clipboard.SetText(new Uri(searchResult.FullPath).LocalPath);
        }
        // the clipboard may be held by another application
        catch (Exception e) when (e is ExternalException or UriFormatException)
        {
            AppLog.For<SearchViewModel>().CopyPathFailed(e);
        }
    }

    private void OpenRepositoryInCursor(Repository repository) =>
        OpenRepositoryIn(repository, _shellLauncher.OpenFolderInCursor, "Cursor");

    private void OpenRepositoryInTerminal(Repository repository) =>
        OpenRepositoryIn(repository, _shellLauncher.OpenFolderInWindowsTerminal, "Windows Terminal");

    private void OpenRepositoryIn(Repository repository, Func<string, bool> open, string application)
    {
        if (!Directory.Exists(repository.Path))
        {
            _messages.Warn($"Directory {repository.Path} does not exist.");
            return;
        }

        if (!open(repository.Path))
        {
            _messages.Warn($"{application} could not be started. Make sure it is installed.");
        }
    }

    private async Task SearchRepositoryAsync(InactiveRepositorySearchResult searchResult, CancellationToken cancellationToken)
    {
        // Search and activation both insert rows. Another insertion would shift the index mid-search.
        using var cts = LinkToResults(cancellationToken);
        await _repositorySearch.WaitAsync(cts.Token).ConfigureAwait(true);
        try
        {
            cts.Token.ThrowIfCancellationRequested();
            int index = Results.IndexOf(searchResult);
            if (index >= 0)
                await SearchEngine.SearchRepositoryAsync(searchResult.Repository, index, cts.Token)
                    .ConfigureAwait(true);
        }
        finally
        {
            _repositorySearch.Release();
        }
    }

    private async Task ActivateRepositoryAsync(InactiveRepositorySearchResult searchResult, CancellationToken cancellationToken)
    {
        searchResult.Repository.Active = true;

        foreach (var repository in Settings.Current.Repositories)
        {
            if (string.Equals(repository.Path, searchResult.Repository.Path, StringComparison.OrdinalIgnoreCase))
                repository.Active = true;
        }

        SettingsManager.SaveSettings(_messages);

        await SearchRepositoryAsync(searchResult, cancellationToken)
            .ConfigureAwait(true);
    }

    public void Dispose()
    {
        _repositorySearch.Dispose();
        _resultsCts?.Dispose();
    }
}
