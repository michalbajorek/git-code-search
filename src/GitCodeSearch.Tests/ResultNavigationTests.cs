using GitCodeSearch.Search.Result;
using System.Collections.Generic;

namespace GitCodeSearch.Tests;

public class ResultNavigationTests
{
    [Fact]
    public void ReusesDisplayOrderUntilTheViewChanges()
    {
        var navigation = new ResultNavigation();
        var query = TestData.FileContentQuery();
        var first = new FileContentSearchResult("foo", "a.cs", 1, 1, 3, query);
        var second = first with { };
        var message = new ErrorSearchResult(query, "error");
        int scans = 0;

        IEnumerable<object> Displayed()
        {
            scans++;
            yield return first;
            yield return message;
            yield return second;
        }

        Assert.Same(first, navigation.Adjacent(Displayed(), null, 1, false));
        Assert.Same(message, navigation.Adjacent(Displayed(), first, 1, false));
        Assert.Same(second, navigation.Adjacent(Displayed(), first, 1, true));
        Assert.Same(first, navigation.Adjacent(Displayed(), second, 1, true));
        Assert.Same(second, navigation.Adjacent(Displayed(), first, -1, true));
        Assert.Equal(1, scans);

        navigation.Invalidate();
        Assert.Same(first, navigation.Adjacent([first, message], first, 1, true));
        navigation.Invalidate();
        Assert.Null(navigation.Adjacent([message], message, 1, true));
    }
}
