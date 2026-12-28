using GitCodeSearch.Model;
using GitCodeSearch.Services;
using GitCodeSearch.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace GitCodeSearch.Tests;

[Collection(nameof(SettingsCollection))]
public sealed class MainViewModelTests : IDisposable
{
    private readonly Settings _originalSettings = Settings.Current;

    public void Dispose() => Settings.Current = _originalSettings;

    [Fact]
    public async Task RefreshResolvesOldFavouritesAndKeepsTheSelectedLocalBranch()
    {
        using var repo = new TemporaryGitRepository();
        repo.Commit("a.txt", "foo");
        repo.RunGit("branch", "-M", "feature/topic");
        repo.RunGit("branch", "hidden");
        repo.RunGit("update-ref", "refs/remotes/origin/main", "HEAD");
        Settings.Current = new Settings
        {
            Repositories = [repo.Repository],
            FavouriteBranches = [new Branch("origin/main")],
            Branch = new Branch("feature/topic"),
            InvalidBranchRegex = "^hidden$"
        };
        using var services = new ServiceCollection().AddLogging().AddGitCodeSearchServices().BuildServiceProvider();
        var model = services.GetRequiredService<MainViewModel>();

        await model.UpdateBranchesAsync().WaitAsync(TestData.GitTimeout);
        await model.UpdateBranchesAsync().WaitAsync(TestData.GitTimeout);

        Assert.Equal(["", "refs/remotes/origin/main", "refs/heads/feature/topic"], model.Branches.Select(b => b.Revision));
        Assert.True(model.Branches[1].IsFavourite);
        Assert.Same(model.Branches[2], model.Branch);
    }
}
