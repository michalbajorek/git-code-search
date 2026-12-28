using GitCodeSearch.Search.Result;
using GitCodeSearch.ViewModels;
using System.Threading.Tasks;

namespace GitCodeSearch.Tests;

public class PreviewControllerTests
{
    private sealed class Host : IPreviewHost
    {
        public PreviewViewModel? FilePreview => null;
        public bool IsPreviewVisible { get; set; }
        public int Updates { get; private set; }

        public void ShowPreview(PreviewViewModelBase? preview, bool reveal)
        {
            Assert.Null(preview);
            Assert.False(reveal);
            Updates++;
        }
    }

    [Fact]
    public async Task SelectionChangesOnlyUpdateTheVisibleHostOfThatFactory()
    {
        var first = new Host();
        var second = new Host { IsPreviewVisible = true };
        using var tab = TestSearchFactory.Create(host: first).Create("foo", "", _ => { });
        using var other = TestSearchFactory.Create(host: second).Create("foo", "", _ => { });

        await tab.Preview.UpdatePreviewAsync(null);
        Assert.Equal(0, first.Updates);
        first.IsPreviewVisible = true;
        await tab.Preview.UpdatePreviewAsync(new ErrorSearchResult(TestData.FileContentQuery(), "missing"));
        Assert.Equal(1, first.Updates);
        Assert.Equal(0, second.Updates);
        await other.Preview.UpdatePreviewAsync(null);
        Assert.Equal(1, second.Updates);
    }
}
