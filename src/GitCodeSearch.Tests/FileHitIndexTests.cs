using GitCodeSearch.Search.Result;
using System.Collections.ObjectModel;
using System.Linq;

namespace GitCodeSearch.Tests;

public class FileHitIndexTests
{
    [Fact]
    public void ReusesSortedSnapshotsUntilThatFileChanges()
    {
        var index = new FileHitIndex();
        ObservableCollection<ISearchResult> results = [];
        results.CollectionChanged += (_, e) => index.Apply(e, results);
        var query = TestData.FileContentQuery();
        var last = new FileContentSearchResult("foo", "a.cs", 5, 1, 3, query);
        var first = last with { Line = 1 };
        results.Add(last);
        results.Add(first);
        var snapshot = index.GetHits(first);
        Assert.Equal([1, 5], snapshot.Select(h => h.Line));

        for (int i = 0; i < 10_000; i++)
            results.Add(last with { Path = "other.cs", Line = i + 1 });
        results.Add(last with { Query = TestData.FileContentQuery("different") });
        Assert.Same(snapshot, index.GetHits(last));

        results[1] = first with { Line = 2 };
        results.Insert(0, first);
        Assert.Equal([1, 2, 5], index.GetHits(first).Select(h => h.Line));
        Assert.Equal([1, 5], snapshot.Select(h => h.Line));
        results.RemoveAt(0);
        Assert.Equal([2, 5], index.GetHits(last).Select(h => h.Line));
        results.Clear();
        Assert.Empty(index.GetHits(last));
    }
}
