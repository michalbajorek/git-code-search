using GitCodeSearch.Git;
using GitCodeSearch.Model;
using GitCodeSearch.Search;
using GitCodeSearch.Search.Result;
using GitCodeSearch.Services;
using GitCodeSearch.Utilities;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace GitCodeSearch.ViewModels;

internal sealed class SearchViewModel : ViewModelBase, IDisposable
{
    private readonly Settings _settings;
    private readonly ResultActions _actions;
    private readonly Action<Repository?> _onRepositorySearch;
    private readonly SearchExporter _exporter;
    private readonly IGitProcess _gitProcess;
    private SearchSession _session;

    public SearchViewModel(string searchText, string author, Action<Repository?> onRepositorySearch,
        ISettingsService settings, SearchResultsViewModel presentation, PreviewController preview, ResultActions actions, SearchExporter exporter, IGitProcess gitProcess)
    {
        _settings = settings.Current;
        _actions = actions;
        _onRepositorySearch = onRepositorySearch;
        Presentation = presentation;
        TabVisibility = _settings.UseTabs ? Visibility.Visible : Visibility.Collapsed;
        Preview = preview;
        _exporter = exporter;
        _gitProcess = gitProcess;
        Initialize(searchText, author);
    }

    [MemberNotNull(nameof(_session))]
    public void Initialize(string searchText, string author)
    {
        Preview.Cancel();
        _session?.Dispose();
        _session = new SearchSession(searchText, author, _settings, Results, _onRepositorySearch, _gitProcess);
        Presentation.Reset(_session);
        RaisePropertyChanged(nameof(Search));
        RaisePropertyChanged(nameof(Author));
        RaisePropertyChanged(nameof(TabDetails));
    }

    internal PreviewController Preview { get; }
    public SearchResultsViewModel Presentation { get; }
    public ObservableCollection<ISearchResult> Results => Presentation.Results;
    public string Search => _session.Search;
    public string Author => _session.Author;
    internal SearchOptions Options => _session.Options;
    internal CancellationToken ResultsToken => _session.Token;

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

    public Visibility TabVisibility
    {
        get;
        set => SetField(ref field, value);
    }

    public ICommand ShowPreviewCommand => field ??= new RelayCommand<FileContentSearchResult>(Preview.ShowPreviewAsync);
    public ICommand OpenFileCommand => field ??= new RelayCommand<FileContentSearchResult>(_actions.OpenFile);
    public ICommand ViewFileInRemoteCommand => field ??= new RelayCommand<FileContentSearchResult>(_actions.ViewFileInRemoteAsync);
    public ICommand CopyPathCommand => field ??= new RelayCommand<FileContentSearchResult>(_actions.CopyPath);
    public ICommand RevealInExplorerCommand => field ??= new RelayCommand<FileContentSearchResult>(_actions.RevealInExplorer);
    public ICommand CopyHashCommand => field ??= new RelayCommand<CommitMessageSearchResult>(ResultActions.CopyHash);
    public ICommand OpenSolutionCommand => field ??= new RelayCommand<FileContentSearchResult>(_actions.OpenSolution);
    public ICommand SearchRepositoryCommand => field ??= new RelayCommand<InactiveRepositorySearchResult>(SearchRepositoryAsync);
    public ICommand ShowCommitCommand => field ??= new RelayCommand<CommitMessageSearchResult>(_actions.ShowCommitAsync);
    public ICommand ActivateRepositoryCommand => field ??= new RelayCommand<InactiveRepositorySearchResult>(ActivateRepositoryAsync);
    public ICommand ShowDiffCommand => field ??= new RelayCommand<CodeHistorySearchResult>(Preview.ShowDiffAsync);
    public ICommand ViewHistoryFileInRemoteCommand => field ??= new RelayCommand<CodeHistorySearchResult>(_actions.ViewHistoryFileInRemoteAsync);
    public ICommand CopyHistoryPathCommand => field ??= new RelayCommand<CodeHistorySearchResult>(_actions.CopyHistoryPath);
    public ICommand OpenRepositoryInCursorCommand => field ??= new RelayCommand<Repository>(_actions.OpenRepositoryInCursor);
    public ICommand OpenRepositoryInTerminalCommand => field ??= new RelayCommand<Repository>(_actions.OpenRepositoryInTerminal);

    public Task SearchAsync(CancellationToken cancellationToken) => _session.SearchAsync(cancellationToken);

    internal Task RunSearchAsync(Func<CancellationToken, Task> search, CancellationToken cancellationToken) =>
        _session.RunAsync(search, cancellationToken);

    internal Task SaveResultsAsync(string fileName) => _exporter.SaveAsync(fileName, Search, Author, Results);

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

    private Task SearchRepositoryAsync(InactiveRepositorySearchResult result, CancellationToken cancellationToken) =>
        _session.ExpandAsync(result, cancellationToken);

    private async Task ActivateRepositoryAsync(InactiveRepositorySearchResult searchResult, CancellationToken cancellationToken)
    {
        _actions.Activate(searchResult);
        await SearchRepositoryAsync(searchResult, cancellationToken)
            .ConfigureAwait(true);
    }

    public void Close() => Dispose();

    public void Dispose()
    {
        Preview.Cancel();
        _session.Dispose();
    }
}
