using GitCodeSearch.Search.Result;
using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;
using GitCodeSearch.Views;
using Microsoft.Extensions.Logging.Abstractions;

namespace GitCodeSearch.Tests;

public class PreviewViewModelTests
{
    private static PreviewViewModel CreatePreview(FileContentSearchResult result) =>
        new(result, "content", [result], _ => { }, new RecordedMessages(), new RepositoryHelper(new RecordedLauncher(), new RecordedMessages()),
            TestData.RemoteRepositoryProvider, TestData.BlameProvider, NullLogger<PreviewViewModel>.Instance);

    [Fact]
    public void ResultOfTheSameSearchInTheSameFileSharesTheContent()
    {
        var query = TestData.FileContentQuery();
        var preview = CreatePreview(new FileContentSearchResult("foo", "src/a.cs", 1, 1, 3, query));

        Assert.True(preview.SharesContentWith(new FileContentSearchResult("foo", "src/a.cs", 7, 1, 3, query)));
        Assert.False(preview.SharesContentWith(new FileContentSearchResult("foo", "src/b.cs", 1, 1, 3, query)));
    }

    [Fact]
    public void MovingWithinTheSameSnapshotSendsOnlyTheSelectedHit()
    {
        var hit = new FileContentSearchResult("foo", "a.cs", 1, 1, 3, TestData.FileContentQuery());
        var next = hit with { Line = 10 };
        var duplicate = next with { };
        FileContentSearchResult[] hits = [hit, next, duplicate];

        PreviewViewModel Preview(FileContentSearchResult current, FileContentSearchResult[] snapshot) =>
            new(current, "content", snapshot, _ => { }, new RecordedMessages(), new RepositoryHelper(new RecordedLauncher(), new RecordedMessages()),
                TestData.RemoteRepositoryProvider, TestData.BlameProvider, NullLogger<PreviewViewModel>.Instance);

        var previous = Preview(hit, hits);
        var selected = Preview(duplicate, hits);
        Assert.Equal(2, selected.HitIndex);
        Assert.Equal("showHit(10, 1, 3, null)", PreviewView.CreateJavascriptToShowHit(selected, previous));

        var updated = Preview(next, [hit, next, duplicate, hit with { Line = 20 }]);
        Assert.Contains("\"line\":20", PreviewView.CreateJavascriptToShowHit(updated, selected));
    }

    [Fact]
    public void ResultOfANewSearchReadsTheFileAgain()
    {
        // the same text searched again: the file may have changed since the first search
        var preview = CreatePreview(new FileContentSearchResult("foo", "src/a.cs", 1, 1, 3, TestData.FileContentQuery()));

        Assert.False(preview.SharesContentWith(new FileContentSearchResult("foo", "src/a.cs", 1, 1, 3, TestData.FileContentQuery())));
    }
}
