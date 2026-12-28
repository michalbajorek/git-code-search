using System;
using System.Collections.Generic;
using System.Collections.Specialized;

namespace GitCodeSearch.Search.Result;

/// <summary>
/// WPF can ask about the same row more than once. Keep the decision and the hit count
/// together and reuse the formatted fields while the filter is being edited.
/// </summary>
internal sealed class ResultFilterIndex
{
    private readonly Dictionary<ISearchResult, (string Text, bool Visible)> _rows = new(ReferenceEqualityComparer.Instance);
    private string _filter = string.Empty;

    public int Hits { get; private set; }

    public void SetFilter(string filter, IEnumerable<ISearchResult> results)
    {
        _filter = filter;
        Hits = 0;
        foreach (var result in results)
            Add(result);
    }

    public bool Includes(object item) => item is ISearchResult result &&
        (_rows.TryGetValue(result, out var row) ? row.Visible : Matches(result, Format(result)));

    public void Apply(NotifyCollectionChangedEventArgs change, IEnumerable<ISearchResult> results)
    {
        if (change.Action == NotifyCollectionChangedAction.Reset)
        {
            _rows.Clear();
            SetFilter(_filter, results);
            return;
        }

        if (change.Action == NotifyCollectionChangedAction.Move)
            return;

        if (change.OldItems != null)
        {
            foreach (ISearchResult result in change.OldItems)
                if (_rows.Remove(result, out var row) && row.Visible && ResultCounts.IsHit(result))
                    Hits--;
        }

        if (change.NewItems != null)
        {
            foreach (ISearchResult result in change.NewItems)
                Add(result);
        }
    }

    private void Add(ISearchResult result)
    {
        string text = _rows.TryGetValue(result, out var row) ? row.Text : Format(result);
        bool visible = Matches(result, text);
        _rows[result] = (text, visible);
        if (visible && ResultCounts.IsHit(result))
            Hits++;
    }

    // Keep only the location of a file hit. The result already holds its potentially long line.
    private static string Format(ISearchResult result) =>
        result is FileContentSearchResult file ? file.Location : result.ToString() ?? string.Empty;

    private bool Matches(ISearchResult result, string text)
    {
        if (text.Contains(_filter, StringComparison.OrdinalIgnoreCase))
            return true;
        if (result is not FileContentSearchResult file)
            return false;
        if (file.Text.Contains(_filter, StringComparison.OrdinalIgnoreCase))
            return true;

        // A pasted filter may span the space between the location and the code.
        for (int i = _filter.IndexOf(' ', StringComparison.Ordinal); i >= 0; i = _filter.IndexOf(' ', i + 1))
        {
            if (text.AsSpan().EndsWith(_filter.AsSpan(0, i), StringComparison.OrdinalIgnoreCase) &&
                file.Text.AsSpan().StartsWith(_filter.AsSpan(i + 1), StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}
