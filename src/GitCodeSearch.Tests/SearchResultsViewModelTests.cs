using GitCodeSearch.Search.Result;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace GitCodeSearch.Tests;

public class SearchResultsViewModelTests
{
    [Fact]
    public void TabBindingsFollowNewResultsAndResetOnReuse()
    {
        DispatcherTest.Run(async () =>
        {
            using var tab = TestSearchFactory.Create().Create("foo", "", _ => { });
            var count = new TextBlock { DataContext = tab };
            var summary = new TextBlock { DataContext = tab };
            count.SetBinding(TextBlock.TextProperty, "Presentation.HitCount");
            summary.SetBinding(TextBlock.TextProperty, "Presentation.Summary");
            var hit = new FileContentSearchResult("foo", "a.txt", 1, 1, 3, TestData.FileContentQuery());

            await tab.RunSearchAsync(_ =>
            {
                tab.Results.Add(hit);
                return Task.CompletedTask;
            }, CancellationToken.None);

            Assert.Equal("1", count.Text);
            Assert.StartsWith("1 result", summary.Text);
            tab.Presentation.ResultFilter = "missing";
            Assert.StartsWith("0 of 1 result", summary.Text);

            tab.Initialize("other", "");
            Assert.Equal("0", count.Text);
            Assert.Empty(summary.Text);
            Assert.Empty(tab.Presentation.ResultFilter);
            Assert.Empty(tab.Presentation.FileHits.GetHits(hit));
        });
    }
}
