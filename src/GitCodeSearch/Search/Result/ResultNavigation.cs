using System.Collections.Generic;

namespace GitCodeSearch.Search.Result;

/// <summary>
/// The order visible in WPF can differ from the search order after grouping or filtering.
/// Keep it until the view or the expansion of a group changes.
/// </summary>
internal sealed class ResultNavigation
{
    private readonly List<object> _items = [];
    private readonly Dictionary<object, int> _positions = new(ReferenceEqualityComparer.Instance);

    public void Invalidate()
    {
        if (_items.Count == 0)
            return;

        _items.Clear();
        _positions.Clear();
    }

    public object? Adjacent(IEnumerable<object> displayed, object? current, int direction, bool fileContentOnly)
    {
        if (_items.Count == 0)
        {
            foreach (var item in displayed)
            {
                _positions[item] = _items.Count;
                _items.Add(item);
            }
        }

        int index = current != null && _positions.TryGetValue(current, out int position)
            ? position : direction > 0 ? -1 : 0;
        for (int i = 0; i < _items.Count; i++)
        {
            index = (index + direction + _items.Count) % _items.Count;
            if (!fileContentOnly || _items[index] is FileContentSearchResult)
                return _items[index];
        }

        return null;
    }
}
