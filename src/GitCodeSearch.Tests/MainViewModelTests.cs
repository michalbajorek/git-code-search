using GitCodeSearch.Factories;
using GitCodeSearch.Model;
using GitCodeSearch.Services;
using GitCodeSearch.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace GitCodeSearch.Tests;

public sealed class MainViewModelTests
{
    [Fact]
    public void EachHostSharesSettingsOnlyWithItsOwnTabsAndSettingsWindow()
    {
        static ServiceProvider CreateHost() => new ServiceCollection().AddLogging().AddGitCodeSearchServices()
            .AddSingleton<ISettingsService>(new TestSettingsService()).BuildServiceProvider();

        using var first = CreateHost();
        using var second = CreateHost();
        var main = first.GetRequiredService<MainViewModel>();
        main.IsRegex = true;
        first.GetRequiredService<Settings>().GroupResults = false;

        using var tab = first.GetRequiredService<ISearchViewModelFactory>().Create("foo", "", _ => { });
        using var other = second.GetRequiredService<ISearchViewModelFactory>().Create("foo", "", _ => { });
        using var dialog = first.GetRequiredService<ISettingsViewModelFactory>().Create();

        Assert.True(tab.Options.IsRegex);
        Assert.False(other.Options.IsRegex);
        Assert.False(tab.Presentation.IsGrouped);
        Assert.False(dialog.GroupResults);
        Assert.True(other.Presentation.IsGrouped);
        Assert.Same(first.GetRequiredService<ISettingsService>().Current, first.GetRequiredService<Settings>());
    }

    [Fact]
    public async Task RefreshResolvesOldFavouritesAndKeepsTheSelectedLocalBranch()
    {
        using var repo = new TemporaryGitRepository();
        repo.Commit("a.txt", "foo");
        repo.RunGit("branch", "-M", "feature/topic");
        repo.RunGit("branch", "hidden");
        repo.RunGit("update-ref", "refs/remotes/origin/main", "HEAD");
        var settings = new Settings
        {
            Repositories = [repo.Repository],
            FavouriteBranches = [new Branch("origin/main")],
            Branch = new Branch("feature/topic"),
            InvalidBranchRegex = "^hidden$"
        };
        using var services = new ServiceCollection().AddLogging().AddGitCodeSearchServices()
            .AddSingleton<ISettingsService>(new TestSettingsService(settings)).BuildServiceProvider();
        var model = services.GetRequiredService<MainViewModel>();

        await model.UpdateBranchesAsync().WaitAsync(TestData.GitTimeout);
        await model.UpdateBranchesAsync().WaitAsync(TestData.GitTimeout);

        Assert.Equal(["", "refs/remotes/origin/main", "refs/heads/feature/topic"], model.Branches.Select(b => b.Revision));
        Assert.True(model.Branches[1].IsFavourite);
        Assert.Same(model.Branches[2], model.Branch);
    }
}
