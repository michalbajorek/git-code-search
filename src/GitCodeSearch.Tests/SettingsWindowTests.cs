using GitCodeSearch.Model;
using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;

namespace GitCodeSearch.Tests;

/// <summary>
/// Every option of the settings window reaches the settings file and comes back. A new member of <see cref="Settings"/> has to be
/// added here, to <see cref="_options"/> or to <see cref="_notInTheWindow"/>: an option left out of
/// <see cref="SettingsViewModel.CopyTo"/> looks as if it worked, but is not saved.
/// </summary>
[Collection(nameof(SettingsCollection))]
public sealed class SettingsWindowTests : IDisposable
{
    private readonly Settings _originalSettings = Settings.Current;
    private readonly string _directory = Directory.CreateTempSubdirectory("GitCodeSearchSettings").FullName;

    public SettingsWindowTests() => Settings.Current = new Settings();

    public void Dispose()
    {
        Settings.Current = _originalSettings;
        Directory.Delete(_directory, recursive: true);
    }

    /// <summary>
    /// How the user changes an option in the window, and the value saved then, which is not the default one.
    /// </summary>
    private static readonly Dictionary<string, (Action<SettingsViewModel> Change, object Expected)> _options = new()
    {
        [nameof(Settings.Repositories)] = (w => w.Repositories.Add(new RepositoryViewModel(@"C:\none\a", active: false)),
            new Repositories { new Repository(@"C:\none\a", false) }),
        [nameof(Settings.AutoFetchInterval)] = (w => { w.IsAutoFetchEnabled = true; w.AutoFetchMinutes = 30; }, 30),

        [nameof(Settings.ShowInactiveRepositoriesInSearchResult)] = (w => w.ShowInactiveRepositoriesInSearchResult = false, false),
        [nameof(Settings.WarnOnMissingBranch)] = (w => w.WarnOnMissingBranch = false, false),
        [nameof(Settings.UseTabs)] = (w => w.UseTabs = false, false),
        [nameof(Settings.GroupResults)] = (w => w.GroupResults = false, false),
        [nameof(Settings.GlobalHotKeyEnabled)] = (w => w.GlobalHotKeyEnabled = false, false),
        [nameof(Settings.GlobalHotKey)] = (w => w.GlobalHotKey = "Ctrl+Alt+G", "Ctrl+Alt+G"),
        [nameof(Settings.PasteClipboardOnHotKey)] = (w => w.PasteClipboardOnHotKey = false, false),
        [nameof(Settings.SearchOnHotKey)] = (w => w.SearchOnHotKey = true, true),
        [nameof(Settings.RunInBackground)] = (w => w.RunInBackground = false, false),
        [nameof(Settings.StartWithWindows)] = (w => w.StartWithWindows = true, true),

        [nameof(Settings.FavouriteBranches)] = (w => { w.NewFavourite = "origin/main"; w.AddFavouriteCommand.Execute(null); },
            new List<Branch> { new("origin/main") }),
        [nameof(Settings.InvalidBranchRegex)] = (w => w.InvalidBranchRegex = "^origin/old", "^origin/old"),

        [nameof(Settings.Theme)] = (w => w.Theme = AppTheme.Dark, AppTheme.Dark),
        [nameof(Settings.PreviewTheme)] = (w => w.PreviewTheme = "monokai", "monokai"),
        [nameof(Settings.AccentColor)] = (w => w.AccentColor = "#2E7D32", "#2E7D32"),
        [nameof(Settings.FileColors)] = (w => { while (w.FileColors.Count > 1) w.FileColors.RemoveAt(1); w.FileColors[0].Color = "#112233"; },
            new List<FileColor> { new(".cs", "#112233") }),
        [nameof(Settings.OtherFilesColor)] = (w => w.OtherFilesColor.Color = "#445566", "#445566"),
    };

    /// <summary>
    /// Set in the main window or kept by the application itself.
    /// </summary>
    private static readonly string[] _notInTheWindow =
    [
        nameof(Settings.Branch), nameof(Settings.Pattern), nameof(Settings.SearchType),
        nameof(Settings.IsCaseSensitive), nameof(Settings.IsRegex), nameof(Settings.IsWholeWord),
        nameof(Settings.ShowPreview), nameof(Settings.PreviewWidth), nameof(Settings.MainWindow), nameof(Settings.SettingsWindow),
        nameof(Settings.SearchHistory), nameof(Settings.RecentPaletteCommands), nameof(Settings.StillRunningShown),
    ];

    public static TheoryData<string> OptionNames => [.. _options.Keys];

    /// <summary>
    /// The members of the settings with their values as they are saved.
    /// </summary>
    private static Dictionary<string, string> Values(Settings settings)
    {
        const BindingFlags Instance = BindingFlags.Public | BindingFlags.Instance;
        return typeof(Settings).GetProperties(Instance).ToDictionary(p => p.Name, p => Json(p.GetValue(settings)))
            .Concat(typeof(Settings).GetFields(Instance).ToDictionary(f => f.Name, f => Json(f.GetValue(settings))))
            .ToDictionary();
    }

    private static string Json(object? value) => JsonSerializer.Serialize(value, value?.GetType() ?? typeof(object));

    /// <summary>
    /// OK in the window, then the next start of the application. Not ApplySettings, which writes the settings of the user.
    /// </summary>
    private Settings SaveAndLoad(SettingsViewModel window)
    {
        string path = Path.Combine(_directory, ".gitcodesearch");
        var settings = new Settings();
        window.CopyTo(settings);
        SettingsManager.Save(path, settings);

        var loaded = SettingsManager.Load(path, out string? error);
        Assert.Null(error);
        return loaded;
    }

    [Fact]
    public void EveryMemberOfTheSettingsIsCovered()
    {
        Assert.Equal(Values(new Settings()).Keys.Order(), _options.Keys.Concat(_notInTheWindow).Order());
    }

    [Theory]
    [MemberData(nameof(OptionNames))]
    public void ChangedOptionIsSavedAndShownAgain(string name)
    {
        var (change, value) = _options[name];
        var expected = Values(new Settings());
        Assert.NotEqual(Json(value), expected[name]);
        expected[name] = Json(value);

        var window = new SettingsViewModel(new RecordedMessages(), new RecordedLauncher());
        change(window);
        var saved = SaveAndLoad(window);

        // the other options keep their values
        Assert.Equal(expected, Values(saved));

        // opened again and confirmed without a change
        Settings.Current = saved;
        Assert.Equal(expected, Values(SaveAndLoad(new SettingsViewModel(new RecordedMessages(), new RecordedLauncher()))));
    }
}
