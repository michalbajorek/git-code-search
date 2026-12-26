using GitCodeSearch.Model;
using System;

namespace GitCodeSearch.Tests;

public class RepositoryStatusTests
{
    [Fact]
    public void ParsesBranchUpstreamAndChanges()
    {
        var lastFetch = new DateTime(2026, 11, 16, 12, 0, 0);
        string[] lines =
        [
            "# branch.oid 0123456789abcdef",
            "# branch.head main",
            "# branch.upstream origin/main",
            "# branch.ab +2 -3",
            "1 .M N... 100644 100644 100644 aaa bbb src/a.cs",
            "2 R. N... 100644 100644 100644 aaa bbb R100 src/new.cs\tsrc/old.cs",
            "u UU N... 100644 100644 100644 100644 aaa bbb ccc src/c.cs",
            "? new.txt",
        ];

        var status = RepositoryStatus.Parse(lines, lastFetch);

        Assert.Equal(new RepositoryStatus("main", "origin/main", 2, 3, 3, 1, lastFetch), status);
        Assert.Equal("↓3 ↑2 ●4", status!.Badge);
    }

    [Fact]
    public void BranchWithoutUpstream()
    {
        var status = RepositoryStatus.Parse(["# branch.head feature"], null);

        Assert.NotNull(status);
        Assert.Null(status.Upstream);
        Assert.False(status.HasChanges);
        Assert.Equal(string.Empty, status.Badge);
    }

    [Fact]
    public void ReturnsNullWithoutBranch()
    {
        Assert.Null(RepositoryStatus.Parse(["? new.txt"], null));
    }

    [Fact]
    public void DescribesUpstreamAndLocalChanges()
    {
        var status = new RepositoryStatus("main", "origin/main", Ahead: 2, Behind: 3, Changes: 1, Untracked: 1, LastFetch: null);

        Assert.Equal(
            [
                "Branch: main → origin/main",
                "3 commit(s) to pull, 2 to push",
                "1 changed file(s), 1 untracked",
                "Never fetched"
            ],
            status.Description.Split(Environment.NewLine));
    }

    [Fact]
    public void DescribesBranchWithoutUpstream()
    {
        var status = new RepositoryStatus("feature", null, Ahead: 0, Behind: 0, Changes: 0, Untracked: 0, LastFetch: null);

        Assert.Equal(
            [
                "Branch: feature (no upstream)",
                "No uncommitted changes",
                "Never fetched"
            ],
            status.Description.Split(Environment.NewLine));
    }
}
