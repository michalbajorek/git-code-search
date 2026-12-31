using GitCodeSearch.Git.Implementations;
using GitCodeSearch.Model;
using GitCodeSearch.Services;
using GitCodeSearch.Utilities;
using Microsoft.Extensions.Logging;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;

namespace GitCodeSearch.ViewModels;

internal class SettingsViewModel : ViewModelBase, IDisposable
{
    internal enum SettingsSection
    {
        Repositories,
        Search,
        Branches,
        Appearance
    }

    /// <param name="Glyph">Icon of the section in the icon font.</param>
    internal record SectionInfo(SettingsSection Section, string Title, string Glyph, string Description);

    public static IReadOnlyList<SectionInfo> Sections { get; } =
    [
        new(SettingsSection.Repositories, "Repositories", "", "The repositories to search; only the active ones are searched."),
        new(SettingsSection.Search, "Search", "", "How results are shown and what is reported besides the matches."),
        new(SettingsSection.Branches, "Branches", "", "Favourite branches come first in the branch list, matching branches are hidden from it."),
        new(SettingsSection.Appearance, "Appearance", "", "Themes, and the colors of the file names in the search results."),
    ];

    /// <summary>
    /// Intervals offered for the automatic fetch, in minutes.
    /// </summary>
    public static IReadOnlyList<int> DefaultAutoFetchIntervals { get; } = [5, 10, 15, 30, 60];

    private const int DefaultAutoFetchInterval = 15;

    private readonly CancellationTokenSource _statusCts = new();
    private readonly ISettingsService _settings;
    private readonly AppTheme _originalTheme;
    private readonly string _originalAccent;
    private AppTheme _theme;
    private string _accentColor;
    
    private readonly ILogger<SettingsViewModel> _logger;
    private readonly IUserMessages _messages;
    private readonly IDialogService _dialogs;
    private readonly IShellLauncher _shellLauncher;
    private readonly IRegexProvider _regexProvider;
    private readonly IBranchProvider _branchProvider;
    private readonly IRepositoryFetcher _repositoryFetcher;
    private readonly IRepositoryStatusProvider _repositoryStatusProvider;

    public SettingsViewModel(ILogger<SettingsViewModel> logger, IUserMessages messages, IDialogService dialogs, IShellLauncher shellLauncher, IBranchProvider branchProvider,
        IRepositoryFetcher repositoryFetcher, IRegexProvider regexProvider, ISettingsService settingsService,
        IRepositoryStatusProvider repositoryStatusProvider)
    {
        _logger = logger;
        _messages = messages;
        _dialogs = dialogs;
        _shellLauncher = shellLauncher;
        _branchProvider = branchProvider;
        _repositoryFetcher = repositoryFetcher;
        _regexProvider = regexProvider;
        _settings = settingsService;
        _repositoryStatusProvider = repositoryStatusProvider;
        var settings = settingsService.Current;
        _originalTheme = _theme = settings.Theme;
        _originalAccent = _accentColor = settings.AccentColor;
        Repositories = new RepositoriesViewModel(settings.Repositories);
        _branchRefs = [.. settings.FavouriteBranches.Select(b => b.Revision)];
        FavouriteBranches = [.. settings.FavouriteBranches.Select(b => b.ToString())];
        ShowInactiveRepositoriesInSearchResult = settings.ShowInactiveRepositoriesInSearchResult;
        WarnOnMissingBranch = settings.WarnOnMissingBranch;
        UseTabs = settings.UseTabs;
        GroupResults = settings.GroupResults;
        GlobalHotKeyEnabled = settings.GlobalHotKeyEnabled;
        GlobalHotKey = settings.GlobalHotKey;
        PasteClipboardOnHotKey = settings.PasteClipboardOnHotKey;
        SearchOnHotKey = settings.SearchOnHotKey;
        RunInBackground = settings.RunInBackground;
        StartWithWindows = settings.StartWithWindows;
        PreviewTheme = settings.PreviewTheme;
        InvalidBranchRegex = settings.InvalidBranchRegex;

        AddRepositoriesCommand = new RelayCommand(AddRepositoriesAsync);
        RemoveRepositoriesCommand = new RelayCommand<IList>(RemoveRepositories, CanRemoveRepositories);
        RefreshStatusCommand = new RelayCommand(RefreshStatusAsync);
        FetchAllCommand = new RelayCommand(FetchAllAsync);
        OpenRepositoryFolderCommand = new RelayCommand<RepositoryViewModel>(r => _shellLauncher.OpenFileInDefaultProgram(r.Path), r => r.Exists);
        OpenRepositoryInTerminalCommand = new RelayCommand<RepositoryViewModel>(r => _shellLauncher.OpenFolderInWindowsTerminal(r.Path), r => r.Exists);

        AddFavouriteCommand = new RelayCommand(AddFavourite, () => !string.IsNullOrWhiteSpace(NewFavourite));
        RemoveFavouriteCommand = new RelayCommand<string>(branch => FavouriteBranches.Remove(branch));
        MoveFavouriteUpCommand = new RelayCommand<string>(branch => MoveFavourite(branch, -1), branch => FavouriteBranches.IndexOf(branch) > 0);
        MoveFavouriteDownCommand = new RelayCommand<string>(branch => MoveFavourite(branch, 1), branch => FavouriteBranches.IndexOf(branch) is int i && i >= 0 && i < FavouriteBranches.Count - 1);
        ResetInvalidBranchRegexCommand = new RelayCommand(() => InvalidBranchRegex = Settings.DefaultInvalidBranchRegex);

        OtherFilesColor = new FileColorViewModel(string.Empty, settings.OtherFilesColor, RaiseFileColorsChanged);
        SetFileColors(settings.FileColors);
        SetAccentCommand = new RelayCommand<string>(accent => AccentColor = accent);
        UpdateAccentChoices();
        AddFileColorCommand = new RelayCommand(() => FileColors.Add(new FileColorViewModel(string.Empty, Model.FileColorSchemes.Default.OtherFilesColor, RaiseFileColorsChanged)));
        RemoveFileColorCommand = new RelayCommand<FileColorViewModel>(fileColor => { FileColors.Remove(fileColor); RaiseFileColorsChanged(); });

        int interval = settings.AutoFetchInterval;
        _isAutoFetchEnabled = interval > 0;
        AutoFetchMinutes = interval > 0 ? interval : DefaultAutoFetchInterval;
        AutoFetchIntervals = [.. DefaultAutoFetchIntervals.Append(AutoFetchMinutes).Distinct().Order()];

        Repositories.CollectionChanged += Repositories_CollectionChanged;
        foreach (var repository in Repositories)
            repository.PropertyChanged += Repository_PropertyChanged;

        RefreshStatusAsync().Forget();
        LoadBranchesAsync().Forget();
    }

    public SettingsSection SelectedSection
    {
        get;
        set => SetField(ref field, value);
    }

    #region Repositories

    public RepositoriesViewModel Repositories { get; }

    public ICommand AddRepositoriesCommand { get; }
    public ICommand RemoveRepositoriesCommand { get; }
    public ICommand RefreshStatusCommand { get; }
    public ICommand FetchAllCommand { get; }
    public ICommand OpenRepositoryFolderCommand { get; }
    public ICommand OpenRepositoryInTerminalCommand { get; }

    public string RepositoryFilter
    {
        get;
        set
        {
            SetField(ref field, value);
            ApplyRepositoryFilter();
        }
    } = string.Empty;

    /// <summary>
    /// Shows only the active repositories, the ones searched. Applied when it is switched or the filter text changes,
    /// not when a repository is deactivated, so a row does not vanish under the mouse that unchecked it.
    /// </summary>
    public bool ShowActiveOnly
    {
        get;
        set
        {
            SetField(ref field, value);
            ApplyRepositoryFilter();
        }
    }

    private void ApplyRepositoryFilter()
    {
        string text = RepositoryFilter;
        bool activeOnly = ShowActiveOnly;

        CollectionViewSource.GetDefaultView(Repositories).Filter = string.IsNullOrEmpty(text) && !activeOnly
            ? null
            : item => item is RepositoryViewModel r
                && (!activeOnly || r.Active)
                && (string.IsNullOrEmpty(text) || r.Path.Contains(text, StringComparison.OrdinalIgnoreCase));
    }

    public string RepositorySummary
    {
        get
        {
            int active = Repositories.Count(r => r.Active);
            int missing = Repositories.Count(r => !r.Exists);
            string summary = $"{Repositories.Count} {(Repositories.Count == 1 ? "repository" : "repositories")} · {active} active";
            return missing > 0 ? $"{summary} · {missing} not found" : summary;
        }
    }

    /// <summary>
    /// True when all repositories are active, false when none is, null for a mix; setting it activates or deactivates all.
    /// </summary>
    public bool? AreAllRepositoriesActive
    {
        get => Repositories.Count == 0 || Repositories.All(r => !r.Active) ? false
            : Repositories.All(r => r.Active) ? true
            : null;
        set
        {
            // a two-state check box turns the mixed state into false on a click, which activates all, as in Explorer
            bool active = value == true || AreAllRepositoriesActive == null;
            foreach (var repository in Repositories)
                repository.Active = active;
        }
    }

    public bool IsFetching
    {
        get;
        private set => SetField(ref field, value);
    }

    public string FetchProgress
    {
        get;
        private set => SetField(ref field, value);
    } = string.Empty;

    private void Repositories_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var repository in e.OldItems?.OfType<RepositoryViewModel>() ?? [])
            repository.PropertyChanged -= Repository_PropertyChanged;
        foreach (var repository in e.NewItems?.OfType<RepositoryViewModel>() ?? [])
            repository.PropertyChanged += Repository_PropertyChanged;

        RaiseRepositoryStateChanged();
    }

    private void Repository_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(RepositoryViewModel.Active) or nameof(RepositoryViewModel.Path))
            RaiseRepositoryStateChanged();
    }

    private void RaiseRepositoryStateChanged()
    {
        RaisePropertyChanged(nameof(RepositorySummary));
        RaisePropertyChanged(nameof(AreAllRepositoriesActive));
    }

    private async Task AddRepositoriesAsync()
    {
        if (_dialogs.AskRepositoriesFolder() is { } root)
        {
            var gitRepositories = Repositories
                .Select(g => g.Path)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            // a large folder takes a while, the window keeps responding
            List<string> repositories = await Task.Run(() => RepositoryFinder.Find(root))
                .ConfigureAwait(true);
            List<RepositoryViewModel> added = [];
            foreach (string repositoryPath in repositories)
            {
                if (!gitRepositories.Contains(repositoryPath))
                    added.Add(new RepositoryViewModel(repositoryPath));
            }

            foreach (var repository in added)
                Repositories.Add(repository);

            if (repositories.Count == 0)
                _messages.Inform($"There is no git repository in {root}.");

            RefreshStatusAsync(added).Forget();
        }
    }

    private void RemoveRepositories(IList selectedItems)
    {
        foreach (var repository in selectedItems.Cast<RepositoryViewModel>().ToList())
        {
            Repositories.Remove(repository);
        }
    }

    private bool CanRemoveRepositories(IList selectedItems)
    {
        return selectedItems.Count > 0;
    }

    /// <summary>
    /// Stops the status queries, the reading of the branches and the fetch when the settings window is closed.
    /// </summary>
    public void CancelStatus() => _statusCts.Cancel();

    private Task RefreshStatusAsync() => RefreshStatusAsync([.. Repositories]);

    private async Task RefreshStatusAsync(List<RepositoryViewModel> repositories)
    {
        var statuses = new RepositoryStatus?[repositories.Count];
        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = RepositoryStatusViewModel.MaxParallelStatusQueries,
            CancellationToken = _statusCts.Token
        };

        try
        {
            await Parallel.ForAsync(0, repositories.Count, options, async (i, token) =>
                {
                    statuses[i] = await _repositoryStatusProvider.GetStatusAsync(new Repository(repositories[i].Path, repositories[i].Active), token)
                    .ConfigureAwait(false);
                })
                .ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        // a cancelled query returns null, it must not clear the previous status
        if (_statusCts.IsCancellationRequested)
            return;

        for (int i = 0; i < repositories.Count; i++)
        {
            repositories[i].Status = statuses[i];
        }
    }

    private async Task FetchAllAsync()
    {
        var repositories = Repositories.ToList();
        IsFetching = true;

        try
        {
            for (int i = 0; i < repositories.Count; i++)
            {
                FetchProgress = $"Fetching {i + 1} of {repositories.Count}: {repositories[i].Name}";
                await repositories[i].FetchAsync(_repositoryFetcher, _statusCts.Token)
                    .ConfigureAwait(true);
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            IsFetching = false;
            FetchProgress = string.Empty;
        }

        await RefreshStatusAsync()
            .ConfigureAwait(true);
    }

    #endregion

    #region Automatic fetch

    private bool _isAutoFetchEnabled;

    public bool IsAutoFetchEnabled
    {
        get => _isAutoFetchEnabled;
        set => SetField(ref _isAutoFetchEnabled, value);
    }

    public int AutoFetchMinutes
    {
        get;
        set => SetField(ref field, value);
    }

    public IReadOnlyList<int> AutoFetchIntervals { get; }

    /// <summary>
    /// The stored interval, 0 disables the automatic fetch.
    /// </summary>
    public int AutoFetchInterval => IsAutoFetchEnabled ? Math.Max(1, AutoFetchMinutes) : 0;

    #endregion

    #region Search

    public bool ShowInactiveRepositoriesInSearchResult { get; set; }
    public bool WarnOnMissingBranch { get; set; }
    public bool UseTabs { get; set; }
    public bool GroupResults { get; set; }

    public bool GlobalHotKeyEnabled
    {
        get;
        set
        {
            SetField(ref field, value);
            RaisePropertyChanged(nameof(GlobalHotKeyProblem));
        }
    }

    /// <summary>
    /// Set by pressing the keys in the shortcut box, see <see cref="RecordGlobalHotKey"/>.
    /// </summary>
    public string GlobalHotKey
    {
        get;
        set
        {
            SetField(ref field, value);
            RaisePropertyChanged(nameof(GlobalHotKeyProblem));
        }
    }

    public bool PasteClipboardOnHotKey { get; set; }
    public bool SearchOnHotKey { get; set; }

    public bool RunInBackground { get; set; }
    public bool StartWithWindows { get; set; }

    /// <summary>
    /// Why the shortcut does not work: a key without Ctrl, Alt or Win, or one which another application registered;
    /// the latter is known only of the shortcut registered now, the one of the saved settings.
    /// </summary>
    public string GlobalHotKeyProblem =>
        !GlobalHotKeyEnabled ? string.Empty
        : !HotKey.TryParse(GlobalHotKey, out _) ? "Press Ctrl, Alt or Win together with a key."
        : string.Equals(GlobalHotKey, _settings.Current.GlobalHotKey, StringComparison.Ordinal) && _settings.Current.GlobalHotKeyEnabled
            ? GlobalHotKeyRegistration.Problem
            : string.Empty;

    /// <summary>
    /// Takes the keys pressed in the shortcut box as the shortcut; the modifier keys alone change nothing yet.
    /// </summary>
    /// <returns>Whether the keys made a shortcut.</returns>
    public bool RecordGlobalHotKey(ModifierKeys modifiers, Key key)
    {
        var hotKey = new HotKey(modifiers, key);
        if (HotKey.IsModifierKey(key))
            return false;

        GlobalHotKey = hotKey.ToString();
        return hotKey.IsValid;
    }

    #endregion

    #region Branches

    // Keep saved refs even if a repository is offline when the settings are opened.
    private readonly HashSet<string> _branchRefs;

    public ObservableCollection<string> FavouriteBranches { get; }

    /// <summary>
    /// Branches of the active repositories, for the suggestions and the count of hidden branches.
    /// </summary>
    public IReadOnlyList<string> AvailableBranches
    {
        get;
        private set
        {
            SetField(ref field, value);
            UpdateInvalidBranchRegex();
        }
    } = [];

    public string NewFavourite
    {
        get;
        set => SetField(ref field, value);
    } = string.Empty;

    public ICommand AddFavouriteCommand { get; }
    public ICommand RemoveFavouriteCommand { get; }
    public ICommand MoveFavouriteUpCommand { get; }
    public ICommand MoveFavouriteDownCommand { get; }
    public ICommand ResetInvalidBranchRegexCommand { get; }

    public string InvalidBranchRegex
    {
        get;
        set
        {
            SetField(ref field, value);
            UpdateInvalidBranchRegex();
        }
    }

    public string? InvalidBranchRegexError
    {
        get;
        private set
        {
            SetField(ref field, value);
            RaisePropertyChanged(nameof(CanApply));
        }
    }

    public string HiddenBranchesSummary
    {
        get;
        private set => SetField(ref field, value);
    } = string.Empty;

    private async Task LoadBranchesAsync()
    {
        try
        {
            var branches = await _branchProvider.GetAllBranchesAsync(_settings.Current.Repositories.ToList(), _statusCts.Token)
                .ConfigureAwait(true);
            _branchRefs.UnionWith(branches);
            AvailableBranches = [.. branches.Select(r => new Branch(r).ToString()).Order(StringComparer.OrdinalIgnoreCase)];
        }
        catch (OperationCanceledException)
        {
            // the settings window was closed
        }
        catch (Exception e) when (GitProcess.IsGitFailure(e))
        {
            _logger.ReadBranchesFailed(e);
        }
    }

    private void AddFavourite()
    {
        string branch = NewFavourite.Trim();
        if (!FavouriteBranches.Contains(branch))
            FavouriteBranches.Add(branch);
        NewFavourite = string.Empty;
    }

    private void MoveFavourite(string branch, int offset)
    {
        int index = FavouriteBranches.IndexOf(branch);
        int target = index + offset;
        if (index >= 0 && target >= 0 && target < FavouriteBranches.Count)
            FavouriteBranches.Move(index, target);
    }

    private void UpdateInvalidBranchRegex()
    {
        if (!_regexProvider.TryCreate(InvalidBranchRegex, out var regex, out var error))
        {
            InvalidBranchRegexError = error;
            HiddenBranchesSummary = string.Empty;
            return;
        }

        InvalidBranchRegexError = null;

        if (AvailableBranches.Count == 0)
        {
            HiddenBranchesSummary = string.Empty;
            return;
        }

        int hidden = regex == null ? 0 : CountMatches(regex, AvailableBranches.Select(name => Branch.FromDisplayName(name).ShortName));
        HiddenBranchesSummary = $"Hides {hidden} of {AvailableBranches.Count} branches of the active repositories";
    }

    private static int CountMatches(System.Text.RegularExpressions.Regex regex, IEnumerable<string> branches)
    {
        try
        {
            return branches.Count(regex.IsMatch);
        }
        catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            return 0;
        }
    }

    #endregion

    #region Appearance

    public AppTheme Theme
    {
        get => _theme;
        set
        {
            SetField(ref _theme, value);
            // shown at once, Cancel restores the previous theme
            ThemeManager.Apply(value);

            // the samples are adjusted to the background of the theme
            OtherFilesColor?.RefreshSample();
            foreach (var fileColor in FileColors)
                fileColor.RefreshSample();
        }
    }

    public string PreviewTheme { get; set; }

    /// <summary>
    /// Shown at once like the theme, Cancel restores the previous one; see <see cref="Settings.AccentColor"/>.
    /// </summary>
    public string AccentColor
    {
        get => _accentColor;
        set
        {
            SetField(ref _accentColor, value ?? string.Empty);
            ThemeManager.ApplyAccent(_accentColor);
            UpdateAccentChoices();
        }
    }

    /// <summary>
    /// The Windows accent, the blue of the theme (the default) and a few colors which keep white text readable.
    /// </summary>
    public IReadOnlyList<AccentChoiceViewModel> AccentChoices { get; } =
    [
        new("Windows accent color", ThemeManager.SystemAccent, SystemColors.AccentColor),
        new("Blue (default)", string.Empty, System.Windows.Media.Color.FromRgb(0x00, 0x66, 0xCF)),
        new("Teal", "#00838F", System.Windows.Media.Color.FromRgb(0x00, 0x83, 0x8F)),
        new("Green", "#2E7D32", System.Windows.Media.Color.FromRgb(0x2E, 0x7D, 0x32)),
        new("Purple", "#6B46C1", System.Windows.Media.Color.FromRgb(0x6B, 0x46, 0xC1)),
        new("Pink", "#C2185B", System.Windows.Media.Color.FromRgb(0xC2, 0x18, 0x5B)),
        new("Red", "#C62828", System.Windows.Media.Color.FromRgb(0xC6, 0x28, 0x28)),
        new("Orange", "#C2410C", System.Windows.Media.Color.FromRgb(0xC2, 0x41, 0x0C)),
        new("Graphite", "#4B5563", System.Windows.Media.Color.FromRgb(0x4B, 0x55, 0x63)),
    ];

    /// <summary>
    /// Selected for a color picked in the color dialog; it shows that color.
    /// </summary>
    public AccentChoiceViewModel CustomAccent { get; } = new("Custom color", string.Empty, System.Windows.Media.Colors.Gray);

    public RelayCommand<string> SetAccentCommand { get; }

    private void UpdateAccentChoices()
    {
        bool isPreset = false;

        foreach (var choice in AccentChoices)
        {
            choice.IsSelected = IsSameAccent(choice.Value, AccentColor);
            isPreset |= choice.IsSelected;
        }

        CustomAccent.IsSelected = !isPreset;
        if (!isPreset && ThemeManager.TryGetAccentColor(AccentColor, out var color))
            CustomAccent.SetColor(color);
    }

    private static bool IsSameAccent(string a, string b) =>
        string.IsNullOrWhiteSpace(a) ? string.IsNullOrWhiteSpace(b)
        : a == ThemeManager.SystemAccent || b == ThemeManager.SystemAccent ? a == b
        : FileColorViewModel.SameColor(a, b);

    public static IReadOnlyList<string> PreviewThemes { get; } =
        ["auto", "vs", "vs-dark", "hc-black", "monokai", "github-dark", "github-light", "clouds", "clouds-midnight", "xcode-default", "pastels-on-dark"];

    #endregion

    #region File colors

    public ObservableCollection<FileColorViewModel> FileColors { get; } = [];

    /// <summary>
    /// Color of the files no rule names; its extensions are not used.
    /// </summary>
    public FileColorViewModel OtherFilesColor { get; }

    /// <summary>
    /// Number of hues in <see cref="PresetColors"/>, one column each.
    /// </summary>
    public const int PresetColorColumns = 9;

    /// <summary>
    /// Colors offered next to the hex box: blue, teal, green, gold, orange, red, pink, purple and gray,
    /// a row per shade from light to dark. The light shades suit the dark theme, the dark ones the light theme.
    /// </summary>
    public static IReadOnlyList<string> PresetColors { get; } =
    [
        "#93C5FD", "#5EEAD4", "#86EFAC", "#FDE047", "#FDBA74", "#FCA5A5", "#F9A8D4", "#C4B5FD", "#D1D5DB",
        "#60A5FA", "#2DD4BF", "#4ADE80", "#FACC15", "#FB923C", "#F87171", "#F472B6", "#A78BFA", "#9CA3AF",
        "#3B82F6", "#14B8A6", "#22C55E", "#EAB308", "#F97316", "#EF4444", "#EC4899", "#8B5CF6", "#6B7280",
        "#2563EB", "#0D9488", "#16A34A", "#CA8A04", "#EA580C", "#DC2626", "#DB2777", "#7C3AED", "#4B5563",
        "#1D4ED8", "#0F766E", "#15803D", "#A16207", "#C2410C", "#B91C1C", "#BE185D", "#6D28D9", "#374151",
    ];

    public ICommand AddFileColorCommand { get; }
    public ICommand RemoveFileColorCommand { get; }

    public static IReadOnlyList<FileColorScheme> FileColorSchemes => Model.FileColorSchemes.All;

    /// <summary>
    /// The scheme the file colors match, null for own colors; setting a scheme replaces the file colors with it.
    /// </summary>
    public FileColorScheme? SelectedScheme
    {
        get => OtherFilesColor == null ? null : FileColorSchemes.FirstOrDefault(MatchesScheme);
        set
        {
            if (value == null)
                return;

            SetFileColors(value.Colors);
            OtherFilesColor.Color = value.OtherFilesColor;
        }
    }

    public bool IsCustomScheme => SelectedScheme == null;

    private bool MatchesScheme(FileColorScheme scheme) =>
        FileColors.Count == scheme.Colors.Count
        && FileColors.Zip(scheme.Colors).All(pair => pair.First.Matches(pair.Second))
        && FileColorViewModel.SameColor(OtherFilesColor.Color, scheme.OtherFilesColor);

    public bool AreFileColorsValid => OtherFilesColor?.IsValid != false && FileColors.All(c => c.IsValid);

    private void SetFileColors(IEnumerable<FileColor> fileColors)
    {
        FileColors.Clear();
        foreach (var fileColor in fileColors)
            FileColors.Add(new FileColorViewModel(fileColor.Extensions, fileColor.Color, RaiseFileColorsChanged));
        RaiseFileColorsChanged();
    }

    private void RaiseFileColorsChanged()
    {
        RaisePropertyChanged(nameof(AreFileColorsValid));
        RaisePropertyChanged(nameof(CanApply));
        RaisePropertyChanged(nameof(SelectedScheme));
        RaisePropertyChanged(nameof(IsCustomScheme));
    }

    #endregion

    public bool CanApply => InvalidBranchRegexError == null && AreFileColorsValid;

    /// <summary>
    /// Undoes what the window applied while it was open.
    /// </summary>
    internal void RevertPreview()
    {
        ThemeManager.Apply(_originalTheme);
        ThemeManager.ApplyAccent(_originalAccent);
    }

    internal void ApplySettings()
    {
        CopyTo(_settings.Current);

        ThemeManager.ApplyAppearance(_settings.Current);
        _settings.Save(_messages);
    }

    /// <summary>
    /// Every option of the window has to be copied here, the tests check each of them.
    /// </summary>
    internal void CopyTo(Settings settings)
    {
        settings.Repositories = Repositories;
        settings.ShowInactiveRepositoriesInSearchResult = ShowInactiveRepositoriesInSearchResult;
        settings.WarnOnMissingBranch = WarnOnMissingBranch;
        settings.AutoFetchInterval = AutoFetchInterval;

        settings.PreviewTheme = PreviewTheme;
        settings.Theme = Theme;
        settings.AccentColor = AccentColor.Trim();
        settings.UseTabs = UseTabs;
        settings.GroupResults = GroupResults;
        settings.GlobalHotKeyEnabled = GlobalHotKeyEnabled;
        settings.GlobalHotKey = GlobalHotKey;
        settings.PasteClipboardOnHotKey = PasteClipboardOnHotKey;
        settings.SearchOnHotKey = SearchOnHotKey;
        settings.RunInBackground = RunInBackground;
        settings.StartWithWindows = StartWithWindows;

        settings.FavouriteBranches = FavouriteBranches
            .Select(b => b.Trim())
            .Where(b => !string.IsNullOrEmpty(b))
            .Select(b => Branch.FromDisplayName(b).Resolve(_branchRefs))
            .Distinct()
            .ToList();
        settings.InvalidBranchRegex = InvalidBranchRegex;

        // rules without extensions would do nothing
        settings.FileColors = [.. FileColors.Select(c => c.ToModel()).Where(c => c.Extensions.Length > 0)];
        settings.OtherFilesColor = OtherFilesColor.Color.Trim();
    }

    public void Dispose()
    {
        _statusCts?.Dispose();
    }
}
