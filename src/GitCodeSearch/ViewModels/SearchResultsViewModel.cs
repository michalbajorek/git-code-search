using GitCodeSearch.Model;
using GitCodeSearch.Search;
using GitCodeSearch.Search.Result;
using GitCodeSearch.Services;
using GitCodeSearch.Views;
using System;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using static GitCodeSearch.Utilities.TextFormat;

namespace GitCodeSearch.ViewModels;

internal sealed class SearchResultsViewModel : ViewModelBase
{
    private readonly Settings _settings;
    private SearchSession? _session;

    public ObservableCollection<ISearchResult> Results { get; } = [];
    internal FileHitIndex FileHits { get; } = new();

    public SearchResultsViewModel(ISettingsService settings)
    {
        _settings = settings.Current;
        Results.CollectionChanged += (s, e) =>
        {
            _counts.Apply(e, Results);
            FileHits.Apply(e, Results);
            _filterIndex?.Apply(e, Results);
            // before the view, which gets the list in UpdateGrouping and so handles its changes after this
            _order.Apply(e, Results);
            ScheduleSummaryUpdate();
        };
        UpdateGrouping();
    }

    public void Reset(SearchSession session)
    {
        _session?.StateChanged -= OnStateChanged;
        _session = session;
        session.StateChanged += OnStateChanged;
        Results.Clear();
        ResultFilter = string.Empty;
        OnStateChanged();
    }

    private void OnStateChanged()
    {
        RaisePropertyChanged(nameof(IsSearching));
        UpdateSummary();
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
            _settings.GroupResults = value;
            UpdateGrouping();
        }
    }

    public void UpdateGrouping()
    {
        bool grouped = _settings.GroupResults;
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

    public bool IsSearching => _session?.IsSearching == true;
    private bool HasSearched => _session?.HasSearched == true;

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
            if (field == value)
                return;

            SetField(ref field, value);
            if (string.IsNullOrEmpty(value))
                _filterIndex = null;
            else
                (_filterIndex ??= new ResultFilterIndex()).SetFilter(value, Results);

            CollectionViewSource.GetDefaultView(Results).Filter = _filterIndex == null ? null : _filterIndex.Includes;
            UpdateSummary();
        }
    } = string.Empty;

    private ResultFilterIndex? _filterIndex;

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
        int shown = _filterIndex?.Hits ?? hits;
        int files = _counts.Files;
        int repositories = _counts.Repositories;

        string count = shown == hits ? Plural(hits, "result") : $"{shown} of {Plural(hits, "result")}";
        string where = files > 0 ? $" in {Plural(files, "file")}" : string.Empty;
        string summary = $"{count}{where} · {Plural(repositories, "repository", "repositories")}";
        string time = IsSearching ? " · searching…" : HasSearched ? $" · {_session!.Elapsed.TotalSeconds:0.0} s" : string.Empty;
        Summary = HasSearched ? summary + time : string.Empty;

        IsEmptyStateVisible = HasSearched && !IsSearching && shown == 0;
        EmptyStateText = !string.IsNullOrEmpty(ResultFilter) && hits > 0
            ? $"No results match the filter \"{ResultFilter}\"."
            : Results.Count > 0
                ? "No results in the active repositories, see the messages below."
                : $"No results for \"{_session?.Search}\".\nTry turning off Aa (match case) or ab (whole word), or widening the file filter.";
    }

    #endregion
}
