using GitCodeSearch.Git;
using GitCodeSearch.Model;
using GitCodeSearch.Search.Result;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Search;

internal sealed class SearchSession : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _repositorySearch = new(1, 1);
    private readonly ObservableCollection<ISearchResult> _results;
    private readonly SearchEngine _engine;
    private readonly Dictionary<Repository, Repository> _snapshots = [];
    private Stopwatch _timer = new();
    private int _expansions;
    private bool _disposed;

    public SearchSession(string search, string author, Settings settings, ObservableCollection<ISearchResult> results,
        Action<Repository?> onRepositorySearch, IGitProcess gitProcess)
    {
        Search = search;
        Author = author;
        Options = SearchOptions.From(settings);
        Token = _stop.Token;
        _results = results;
        // Activation or edits to the repository list must not change an in-flight search.
        var repositories = settings.Repositories.Select(Snapshot).ToArray();
        _engine = new SearchEngine(search, author, Options, repositories, results, onRepositorySearch, gitProcess);
    }

    private Repository Snapshot(Repository repository)
    {
        if (_snapshots.TryGetValue(repository, out var snapshot))
            return snapshot;

        snapshot = new Repository(repository.Path, repository.Active) { Status = repository.Status };
        _snapshots.Add(repository, snapshot);
        repository.PropertyChanged += RepositoryChanged;
        return snapshot;
    }

    // The group header follows live status, but a search keeps its original path and activity.
    private void RepositoryChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is Repository repository && e.PropertyName == nameof(Repository.Status)
            && _snapshots.TryGetValue(repository, out var snapshot) && snapshot.Path == repository.Path)
            snapshot.Status = repository.Status;
    }

    public string Search { get; }
    public string Author { get; }
    public SearchOptions Options { get; }
    public CancellationToken Token { get; }
    public bool IsSearching => _timer.IsRunning;
    public bool HasSearched { get; private set; }
    public TimeSpan Elapsed => _timer.Elapsed;
    public event Action? StateChanged;

    public Task SearchAsync(CancellationToken cancellationToken) => RunAsync(_engine.SearchAsync, cancellationToken);

    internal async Task RunAsync(Func<CancellationToken, Task> search, CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, Token);
        cts.Token.ThrowIfCancellationRequested();
        HasSearched = true;
        var timer = _timer = Stopwatch.StartNew();
        StateChanged?.Invoke();
        try
        {
            await search(cts.Token).ConfigureAwait(true);
        }
        finally
        {
            timer.Stop();
            if (_timer == timer)
                StateChanged?.Invoke();
        }
    }

    public async Task ExpandAsync(InactiveRepositorySearchResult row, CancellationToken cancellationToken)
    {
        // Search and activation both insert rows. Another insertion would shift the index mid-search.
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, Token);
        cts.Token.ThrowIfCancellationRequested();
        _expansions++;
        try
        {
            await _repositorySearch.WaitAsync(cts.Token).ConfigureAwait(true);
            try
            {
                cts.Token.ThrowIfCancellationRequested();
                int index = _results.IndexOf(row);
                if (index >= 0)
                    await _engine.SearchRepositoryAsync(row.Repository, index, cts.Token).ConfigureAwait(true);
            }
            finally
            {
                _repositorySearch.Release();
            }
        }
        finally
        {
            if (--_expansions == 0 && _disposed)
                _repositorySearch.Dispose();
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        foreach (var repository in _snapshots.Keys)
            repository.PropertyChanged -= RepositoryChanged;
        _snapshots.Clear();
        _stop.Cancel();
        _stop.Dispose();
        // Closing the tab can race with a pending release on the UI thread.
        if (_expansions == 0)
            _repositorySearch.Dispose();
    }
}
