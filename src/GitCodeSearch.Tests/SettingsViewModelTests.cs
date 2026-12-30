using GitCodeSearch.Model;
using GitCodeSearch.ViewModels;
using System;
using System.IO;
using System.Linq;

namespace GitCodeSearch.Tests;

public sealed class SettingsViewModelTests
{
    private static SettingsViewModel Create(Settings settings)
    {
        return TestSettingsViewModel.Create(settings);
    }

    [Fact]
    public void FiltersTheRepositoriesByTextAndActivity()
    {
        var viewModel = Create(new Settings());
        viewModel.Repositories.Clear();
        viewModel.Repositories.Add(new RepositoryViewModel(@"C:\work\alpha", active: true));
        viewModel.Repositories.Add(new RepositoryViewModel(@"C:\work\beta", active: false));
        viewModel.Repositories.Add(new RepositoryViewModel(@"C:\other\gamma", active: true));
        var view = System.Windows.Data.CollectionViewSource.GetDefaultView(viewModel.Repositories);

        string[] Shown() => [.. view.Cast<RepositoryViewModel>().Select(r => r.Name)];

        viewModel.ShowActiveOnly = true;
        Assert.Equal(["alpha", "gamma"], Shown());

        viewModel.RepositoryFilter = "work";
        Assert.Equal(["alpha"], Shown());

        viewModel.ShowActiveOnly = false;
        Assert.Equal(["alpha", "beta"], Shown());

        viewModel.RepositoryFilter = string.Empty;
        Assert.Equal(3, Shown().Length);
    }

    [Fact]
    public void AddsTheRepositoriesOfTheChosenFolderOnce()
    {
        using var repo = new TemporaryGitRepository();
        var dialogs = new RecordedDialogService { RepositoriesFolder = repo.RootDirectory };
        var messages = new RecordedMessages();

        DispatcherTest.Run(async () =>
        {
            var viewModel = TestSettingsViewModel.Create(dialogs: dialogs, messages: messages);
            var add = Assert.IsType<RelayCommand>(viewModel.AddRepositoriesCommand);

            await add.ExecuteAsync();
            Assert.Equal(repo.Path, Assert.Single(viewModel.Repositories).Path);

            await add.ExecuteAsync();
            Assert.Single(viewModel.Repositories);
        });

        Assert.Equal(2, dialogs.Asked);
        Assert.Empty(messages.Informed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TellsThatTheChosenFolderHasNoRepository(bool chosen)
    {
        string directory = Directory.CreateTempSubdirectory("GitCodeSearch.Tests").FullName;
        try
        {
            var dialogs = new RecordedDialogService { RepositoriesFolder = chosen ? directory : null };
            var messages = new RecordedMessages();

            DispatcherTest.Run(async () =>
            {
                var viewModel = TestSettingsViewModel.Create(dialogs: dialogs, messages: messages);
                await Assert.IsType<RelayCommand>(viewModel.AddRepositoriesCommand).ExecuteAsync();
                Assert.Empty(viewModel.Repositories);
            });

            Assert.Equal(1, dialogs.Asked);
            Assert.Equal(chosen ? [$"There is no git repository in {directory}."] : [], messages.Informed);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ShowsTheFolderAndTheStateOfARepository()
    {
        var repository = new RepositoryViewModel(@"C:\work\alpha\")
        {
            Status = new RepositoryStatus("main", "origin/main", Ahead: 1, Behind: 2, Changes: 3, Untracked: 0, LastFetch: null),
        };

        Assert.Equal("alpha", repository.Name);
        Assert.Equal(@"C:\work", repository.Folder);
        Assert.Equal("↓2 ↑1  3 changed", repository.StateText);
        Assert.Equal(6, repository.PendingCount);
        Assert.Equal(string.Empty, new RepositoryViewModel(@"C:\work\beta").StateText);
    }

    [Fact]
    public void DisabledAutoFetchIsStoredAsZero()
    {
        var viewModel = Create(new Settings { AutoFetchInterval = 10 });

        Assert.True(viewModel.IsAutoFetchEnabled);
        Assert.Equal(10, viewModel.AutoFetchMinutes);

        viewModel.IsAutoFetchEnabled = false;

        Assert.Equal(0, viewModel.AutoFetchInterval);
    }

    [Fact]
    public void EnablingAutoFetchOffersTheDefaultInterval()
    {
        var viewModel = Create(new Settings { AutoFetchInterval = 0 });

        viewModel.IsAutoFetchEnabled = true;

        Assert.Equal(15, viewModel.AutoFetchInterval);
    }

    [Fact]
    public void KeepsAnIntervalOutsideTheOfferedOnes()
    {
        var viewModel = Create(new Settings { AutoFetchInterval = 7 });

        Assert.Contains(7, viewModel.AutoFetchIntervals);
        Assert.Equal(7, viewModel.AutoFetchInterval);
    }

    [Fact]
    public void InvalidBranchRegexDisablesApply()
    {
        var viewModel = Create(new Settings());

        viewModel.InvalidBranchRegex = "(cherry-pick";

        Assert.False(viewModel.CanApply);
        Assert.NotNull(viewModel.InvalidBranchRegexError);

        viewModel.ResetInvalidBranchRegexCommand.Execute(null);

        Assert.True(viewModel.CanApply);
        Assert.Equal(Settings.DefaultInvalidBranchRegex, viewModel.InvalidBranchRegex);
    }

    [Fact]
    public void ActiveHeaderShowsMixedStateAndActivatesAll()
    {
        var viewModel = Create(new Settings());
        viewModel.Repositories.Add(new RepositoryViewModel(@"C:\none\a", active: true));
        viewModel.Repositories.Add(new RepositoryViewModel(@"C:\none\b", active: false));

        Assert.Null(viewModel.AreAllRepositoriesActive);

        // a click on a mixed two-state check box sets it to false, which activates all
        viewModel.AreAllRepositoriesActive = false;
        Assert.True(viewModel.AreAllRepositoriesActive);

        viewModel.AreAllRepositoriesActive = false;
        Assert.False(viewModel.AreAllRepositoriesActive);
    }

    [Fact]
    public void AddsFavouriteOnceAndMovesIt()
    {
        var viewModel = Create(new Settings { FavouriteBranches = [new Branch("main")] });

        viewModel.NewFavourite = " develop ";
        viewModel.AddFavouriteCommand.Execute(null);
        viewModel.NewFavourite = "develop";
        viewModel.AddFavouriteCommand.Execute(null);
        viewModel.MoveFavouriteUpCommand.Execute("develop");

        Assert.Equal(["develop", "main"], viewModel.FavouriteBranches);
        Assert.Equal(string.Empty, viewModel.NewFavourite);
    }

    [Fact]
    public void EditingSettingsPreservesLocalAndRemoteFavouritesWithTheSameShortName()
    {
        var local = new Branch("refs/heads/origin/topic");
        var remote = new Branch("refs/remotes/origin/topic");
        using var viewModel = Create(new Settings { FavouriteBranches = [local, remote] });
        var copy = new Settings();

        Assert.Equal(["origin/topic (local)", "origin/topic"], viewModel.FavouriteBranches);
        viewModel.CopyTo(copy);

        Assert.Equal([local, remote], copy.FavouriteBranches);
    }

    [Fact]
    public void MarksMissingRepository()
    {
        var repository = new RepositoryViewModel(@"C:\does-not-exist\repo");

        Assert.False(repository.Exists);
        Assert.Equal("repo", repository.Name);
        Assert.NotNull(repository.StatusDescription);
    }

    [Theory]
    [InlineData(0.5, "just now")]
    [InlineData(1, "1 minute ago")]
    [InlineData(90, "1 hour ago")]
    [InlineData(60 * 24 * 3, "3 days ago")]
    [InlineData(60 * 24 * 65, "2 months ago")]
    public void FormatsLastFetchAge(double minutes, string expected)
    {
        Assert.Equal(expected, RepositoryViewModel.FormatRelative(TimeSpan.FromMinutes(minutes)));
    }
}
