using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;

namespace GitCodeSearch.Search.Result;

/// <summary>
/// Compares results by their position in the result list, kept up to date by its changes. It is the sort of the grouped view,
/// which changes no order but makes it fast: without a sort WPF finds the place of every added result by reading the list
/// from its start, so tens of thousands of results take minutes.
/// </summary>
internal sealed class ResultOrder : IComparer
{
    /// <summary>
    /// Between the keys of results added at the end, for the ones inserted between them later.
    /// </summary>
    private const long Gap = 1L << 32;

    /// <summary>
    /// By reference: the results are records, two of them may be equal.
    /// </summary>
    private readonly Dictionary<object, long> keys_ = new(ReferenceEqualityComparer.Instance);

    private ISearchResult? last_;

    /// <summary>
    /// Applies a change of the list; has to be called before the view handles the change.
    /// The key of a removed result stays until the list is cleared, the view may still compare it.
    /// </summary>
    public void Apply(NotifyCollectionChangedEventArgs change, IReadOnlyList<ISearchResult> results)
    {
        switch (change.Action)
        {
            case NotifyCollectionChangedAction.Add when change.NewItems is { Count: 1 }:
                Insert(change.NewStartingIndex, results);
                break;
            case NotifyCollectionChangedAction.Replace when change is { NewItems: [{ } added], OldItems: [{ } replaced] }:
                keys_[added] = keys_[replaced];
                break;
            case NotifyCollectionChangedAction.Remove:
                break;
            default:
                keys_.Clear();
                Renumber(results);
                break;
        }

        last_ = results.Count > 0 ? results[^1] : null;
    }

    private void Insert(int index, IReadOnlyList<ISearchResult> results)
    {
        long? previous = index > 0 ? keys_[results[index - 1]] : null;

        if (index == results.Count - 1)
        {
            keys_[results[index]] = (previous ?? 0) + Gap;
            return;
        }

        long next = keys_[results[index + 1]];
        long key = (previous ?? next - Gap) + 1;

        // right after the previous one, as the results of a repository are inserted one after another
        if (key < next)
            keys_[results[index]] = key;
        else
            Renumber(results);
    }

    private void Renumber(IReadOnlyList<ISearchResult> results)
    {
        for (int i = 0; i < results.Count; i++)
            keys_[results[i]] = (i + 1) * Gap;
    }

    public int Compare(object? x, object? y)
    {
        if (ReferenceEquals(x, y))
            return 0;

        // a result added at the end is compared with all others of its file, of which there may be thousands
        if (ReferenceEquals(x, last_))
            return 1;

        return keys_[x!].CompareTo(keys_[y!]);
    }
}
