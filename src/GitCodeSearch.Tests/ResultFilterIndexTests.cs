using GitCodeSearch.Search.Result;
using System;
using System.Collections.ObjectModel;
using System.Linq;

namespace GitCodeSearch.Tests;

public class ResultFilterIndexTests
{
    private sealed record CountedCommit(string Subject) :
        CommitMessageSearchResult(Subject, "abc", "abc", "Jan", DateTime.UnixEpoch, TestData.CommitMessageQuery())
    {
        public int Formats { get; private set; }

        public override string ToString()
        {
            Formats++;
            return base.ToString();
        }
    }

    [Fact]
    public void FilterEditsAndStreamingResultsReuseFormattedRows()
    {
        var index = new ResultFilterIndex();
        ObservableCollection<ISearchResult> results = [];
        results.CollectionChanged += (_, e) => index.Apply(e, results);
        index.SetFilter("Fix", results);
        var original = new CountedCommit("fix issue");
        results.Add(original);
        for (int i = 0; i < 1_000; i++)
        {
            results.Add(new CountedCommit("unrelated"));
            Assert.True(index.Includes(original));
            Assert.Equal(1, index.Hits);
        }

        index.SetFilter("unrelated", results);
        Assert.False(index.Includes(original));
        Assert.Equal(1_000, index.Hits);
        Assert.All(results.Cast<CountedCommit>(), commit => Assert.Equal(1, commit.Formats));

        results[1] = new ErrorSearchResult(TestData.FileContentQuery(), "unrelated");
        Assert.True(index.Includes(results[1]));
        Assert.Equal(999, index.Hits);
        results.RemoveAt(2);
        Assert.Equal(998, index.Hits);
        results.Clear();
        Assert.Equal(0, index.Hits);
    }

    [Fact]
    public void FileMatchesExactlyTheSameSubstringsAsItsExportedText()
    {
        var hit = new FileContentSearchResult("fOo bar", "my dir/a.cs", 27, 4, 3, TestData.FileContentQuery());
        var index = new ResultFilterIndex();
        string text = hit.ToString();
        foreach (string filter in new[] { "Foo", "my DIR", "27:4 ", "4 foo b", " ", " foo", "missing", "27 foo", text })
        {
            index.SetFilter(filter, [hit]);
            Assert.Equal(text.Contains(filter, StringComparison.OrdinalIgnoreCase), index.Includes(hit));
        }
    }
}
