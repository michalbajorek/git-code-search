using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;

namespace GitCodeSearch.Search.Result;

/// <summary>
/// The preview keeps a snapshot while more hits can arrive. Only a change to that file
/// invalidates its snapshot, so moving through a file can also reuse the editor decorations.
/// </summary>
internal sealed class FileHitIndex
{
    private sealed class FileHits
    {
        public List<FileContentSearchResult> Items { get; } = [];
        public FileContentSearchResult[]? Snapshot { get; set; }
    }

    private readonly Dictionary<(FileContentSearchQuery Query, string Path), FileHits> _files = [];

    public IReadOnlyList<FileContentSearchResult> GetHits(FileContentSearchResult hit)
    {
        if (!_files.TryGetValue((hit.Query, hit.Path), out var file))
            return [];

        return file.Snapshot ??= [.. file.Items.OrderBy(r => r.Line)];
    }

    public void Apply(NotifyCollectionChangedEventArgs change, IEnumerable<ISearchResult> results)
    {
        if (change.Action == NotifyCollectionChangedAction.Reset)
        {
            _files.Clear();
            foreach (var hit in results.OfType<FileContentSearchResult>())
                Add(hit);
            return;
        }

        if (change.Action == NotifyCollectionChangedAction.Move)
            return;

        if (change.OldItems != null)
        {
            foreach (var item in change.OldItems)
                if (item is FileContentSearchResult hit)
                    Remove(hit);
        }

        if (change.NewItems != null)
        {
            foreach (var item in change.NewItems)
                if (item is FileContentSearchResult hit)
                    Add(hit);
        }
    }

    private void Add(FileContentSearchResult hit)
    {
        var key = (hit.Query, hit.Path);
        if (!_files.TryGetValue(key, out var file))
            _files.Add(key, file = new FileHits());

        file.Items.Add(hit);
        file.Snapshot = null;
    }

    private void Remove(FileContentSearchResult hit)
    {
        var key = (hit.Query, hit.Path);
        var file = _files[key];
        file.Items.RemoveAt(file.Items.FindIndex(r => ReferenceEquals(r, hit)));
        file.Snapshot = null;
        if (file.Items.Count == 0)
            _files.Remove(key);
    }
}
