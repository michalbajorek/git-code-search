using GitCodeSearch.Git;
using GitCodeSearch.Model;
using GitCodeSearch.Search;
using GitCodeSearch.Search.Result;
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
        Settings settings, SearchResultsViewModel presentation, PreviewController preview, ResultActions actions, SearchExporter exporter, IGitProcess gitProcess)
    {
        _settings = settings;
        _actions = actions;
        _onRepositorySearch = onRepositorySearch;
        Presentation = presentation;
        TabVisibility = settings.UseTabs ? Visibility.Visible : Visibility.Collapsed;
        Preview = preview;
        _exporter = exporter;
        _gitProcess = gitProcess;
        Initialize(searchText, author);

        ShowPreviewCommand = new RelayCommand<FileContentSearchResult>(Preview.ShowPreviewAsync);
        OpenFileCommand = new RelayCommand<FileContentSearchResult>(actions.OpenFile);
        ViewFileInRemoteCommand = new RelayCommand<FileContentSearchResult>(actions.ViewFileInRemoteAsync);
        CopyPathCommand = new RelayCommand<FileContentSearchResult>(ResultActions.CopyPath);
        RevealInExplorerCommand = new RelayCommand<FileContentSearchResult>(actions.RevealInExplorer);
        CopyHashCommand = new RelayCommand<CommitMessageSearchResult>(ResultActions.CopyHash);
        OpenSolutionCommand = new RelayCommand<FileContentSearchResult>(actions.OpenSolution);
        SearchRepositoryCommand = new RelayCommand<InactiveRepositorySearchResult>(SearchRepositoryAsync);
        ShowCommitCommand = new RelayCommand<CommitMessageSearchResult>(actions.ShowCommitAsync);
        ActivateRepositoryCommand = new RelayCommand<InactiveRepositorySearchResult>(ActivateRepositoryAsync);
        ShowDiffCommand = new RelayCommand<CodeHistorySearchResult>(Preview.ShowDiffAsync);
        ViewHistoryFileInRemoteCommand = new RelayCommand<CodeHistorySearchResult>(actions.ViewHistoryFileInRemoteAsync);
        CopyHistoryPathCommand = new RelayCommand<CodeHistorySearchResult>(ResultActions.CopyHistoryPath);
        OpenRepositoryInCursorCommand = new RelayCommand<Repository>(actions.OpenRepositoryInCursor);
        OpenRepositoryInTerminalCommand = new RelayCommand<Repository>(actions.OpenRepositoryInTerminal);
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
