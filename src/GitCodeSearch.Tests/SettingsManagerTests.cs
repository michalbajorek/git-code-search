using GitCodeSearch.Model;
using GitCodeSearch.Utilities;
using System;
using System.IO;

namespace GitCodeSearch.Tests;

public sealed class SettingsManagerTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("GitCodeSearchSettings").FullName;

    private string SettingsPath => Path.Combine(_directory, ".gitcodesearch");

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void ServicesLoadAndSaveOnlyTheirOwnFile()
    {
        var messages = new RecordedMessages();
        var first = new SettingsManager(SettingsPath, messages);
        var secondPath = Path.Combine(_directory, "other.json");
        var second = new SettingsManager(secondPath, messages);
        first.Current.Pattern = "*.cs";
        first.Current.AutoFetchInterval = 17;
        second.Current.AutoFetchInterval = 42;

        second.Save(messages);
        first.Save(messages);

        Assert.Equal(17, new SettingsManager(SettingsPath, messages).Current.AutoFetchInterval);
        Assert.Equal(42, new SettingsManager(secondPath, messages).Current.AutoFetchInterval);
        Assert.Equal("*", second.Current.Pattern);
        Assert.Empty(messages.Errored);
    }

    [Fact]
    public void MissingFileGivesDefaultsWithoutError()
    {
        var settings = SettingsManager.Load(SettingsPath, out string? error);

        Assert.Null(error);
        Assert.Empty(settings.Repositories);
    }

    [Fact]
    public void SavedSettingsAreLoadedBack()
    {
        var settings = new Settings { Repositories = [new Repository(@"C:\repo", true)], AutoFetchInterval = 10 };

        SettingsManager.Save(SettingsPath, settings);
        var loaded = SettingsManager.Load(SettingsPath, out string? error);

        Assert.Null(error);
        Assert.Equal(@"C:\repo", Assert.Single(loaded.Repositories).Path);
        Assert.Equal(10, loaded.AutoFetchInterval);
        Assert.False(File.Exists(SettingsPath + ".tmp"));
    }

    [Fact]
    public void SavesFullRefsForTheSelectionAndFavourites()
    {
        var local = new Branch("refs/heads/origin/topic");
        var remote = new Branch("refs/remotes/origin/topic");
        SettingsManager.Save(SettingsPath, new Settings { Branch = local, FavouriteBranches = [local, remote] });

        var loaded = SettingsManager.Load(SettingsPath, out string? error);

        Assert.Null(error);
        Assert.Equal(local, loaded.Branch);
        Assert.Equal([local, remote], loaded.FavouriteBranches);
    }

    [Fact]
    public void CorruptFileIsCopiedAsideBeforeTheDefaultsAreUsed()
    {
        const string Corrupt = "{ \"GitRepositores\": [ { \"Path\": \"C:\\\\repo\", ";
        File.WriteAllText(SettingsPath, Corrupt);

        var settings = SettingsManager.Load(SettingsPath, out string? error);

        Assert.NotNull(error);
        Assert.Empty(settings.Repositories);

        string backup = Assert.Single(Directory.GetFiles(_directory, ".gitcodesearch.corrupt-*"));
        Assert.Equal(Corrupt, File.ReadAllText(backup));
        Assert.Contains(backup, error);

        // the defaults saved on exit replace the file, the copy stays
        SettingsManager.Save(SettingsPath, settings);
        Assert.Equal(Corrupt, File.ReadAllText(backup));
    }
}
