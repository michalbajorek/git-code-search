using GitCodeSearch.Factories;
using GitCodeSearch.Model;
using GitCodeSearch.Search.Result;
using GitCodeSearch.Services;
using GitCodeSearch.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GitCodeSearch.Tests;

[Collection(nameof(SettingsCollection))]
public sealed class MainViewModelTests
{
    private static ServiceProvider CreateServices(TestSettingsService settings, RecordedDialogService dialogs) =>
        new ServiceCollection().AddLogging().AddGitCodeSearchServices()
            .AddSingleton<ISettingsService>(settings).AddSingleton<IDialogService>(dialogs).BuildServiceProvider();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SettingsAreAppliedOnlyWhenAccepted(bool accepted)
    {
        SettingsViewModel.SettingsSection? shown = null;
        var settings = new TestSettingsService();
        var dialogs = new RecordedDialogService
        {
            OnSettings = window =>
            {
                shown = window.SelectedSection;
                window.WarnOnMissingBranch = false;
                return accepted;
            }
        };
        using var services = CreateServices(settings, dialogs);
        var model = services.GetRequiredService<MainViewModel>();
        int applied = 0;
        model.SettingsApplied += () => applied++;

        var open = Assert.IsType<RelayCommand<SettingsViewModel.SettingsSection>>(model.OpenSettingsSectionCommand);
        await open.ExecuteAsync(SettingsViewModel.SettingsSection.Search).WaitAsync(TestData.GitTimeout);

        Assert.Equal(1, dialogs.Asked);
        Assert.Equal(SettingsViewModel.SettingsSection.Search, shown);
        Assert.Equal(!accepted, settings.Current.WarnOnMissingBranch);
        Assert.Equal(accepted ? 1 : 0, settings.Saves);
        Assert.Equal(accepted ? 1 : 0, applied);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ResultsOfTheShownTabAreSavedOnlyWhenAFileIsChosen(bool chosen)
    {
        string directory = Directory.CreateTempSubdirectory("GitCodeSearch.Tests").FullName;
        try
        {
            string path = Path.Combine(directory, "results.txt");
            var dialogs = new RecordedDialogService { ResultsFile = chosen ? path : null };
            using var services = CreateServices(new TestSettingsService(), dialogs);
            var model = services.GetRequiredService<MainViewModel>();
            using var tab = services.GetRequiredService<ISearchViewModelFactory>().Create("foo", "", _ => { });
            tab.Results.Add(new FileContentSearchResult("foo bar", "src/a.cs", 3, 1, 3, TestData.FileContentQuery()));
            model.SearchController.Add(tab);
            model.SearchController.CurrentIndex = 0;

            await Assert.IsType<RelayCommand>(model.SaveResultsCommand).ExecuteAsync().WaitAsync(TestData.GitTimeout);

            Assert.Equal(1, dialogs.Asked);
            string[] saved = File.Exists(path) ? await File.ReadAllLinesAsync(path) : [];
            Assert.Equal(chosen ? [tab.Results[0].ToString()!] : [], saved);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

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

    /// <summary>
    /// The container disposes what it keeps: it would keep the view model of every opening of the settings until the application ends.
    /// </summary>
    [Fact]
    public void ContainerDoesNotKeepTheSettingsWindow()
    {
        using var services = CreateServices(new TestSettingsService(), new RecordedDialogService());
        using var dialog = services.GetRequiredService<ISettingsViewModelFactory>().Create();

        services.Dispose();

        // throws when the view model is disposed
        dialog.CancelStatus();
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
