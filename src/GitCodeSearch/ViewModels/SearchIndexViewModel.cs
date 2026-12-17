using GitCodeSearch.Model;
using GitCodeSearch.Search.Index;
using GitCodeSearch.Utilities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace GitCodeSearch.ViewModels;

/// <summary>
/// The search index in the main window: switching it on and off (<see cref="Settings.UseSearchIndex"/>), its progress
/// in the status bar, and the commands of the palette which rebuild it and show its state.
/// </summary>
internal class SearchIndexViewModel : ViewModelBase
{
    private readonly SearchIndexService service_;
    private readonly Dispatcher dispatcher_ = Dispatcher.CurrentDispatcher;
    private readonly System.Threading.Lock updateLock_ = new();
    private bool updateScheduled_;

    public SearchIndexViewModel(SearchIndexService service)
    {
        service_ = service;
        service_.ProgressChanged += (_, _) => ScheduleUpdate();
        CancelCommand = new RelayCommand(CancelAsync);
        RebuildCommand = new RelayCommand(RebuildAsync, () => Settings.Current.UseSearchIndex);
        ShowStatusCommand = new RelayCommand(ShowStatus);
    }

    public ICommand CancelCommand { get; }
    public ICommand RebuildCommand { get; }
    public ICommand ShowStatusCommand { get; }

    public bool IsIndexing { get; private set => SetField(ref field, value); }

    /// <summary>
    /// The number of repositories which wait, the current one included.
    /// </summary>
    public int PendingCount { get; private set => SetField(ref field, value); }

    public Repository? CurrentRepository { get; private set => SetField(ref field, value); }

    /// <summary>
    /// Starts the work and queues all repositories, when the option is on; at the start of the application and after the settings changed.
    /// </summary>
    public void Start()
    {
        if (!Settings.Current.UseSearchIndex)
            return;

        service_.Start();
        IndexAll();
    }

    /// <summary>
    /// Applies a change of <see cref="Settings.UseSearchIndex"/> or of the repositories: switched off, the work stops
    /// and the index may be deleted; on, every repository is brought up to date.
    /// </summary>
    public async Task ApplySettingsAsync(bool wasEnabled)
    {
        if (Settings.Current.UseSearchIndex)
        {
            Start();
            return;
        }

        if (!wasEnabled)
            return;

        await service_.StopAsync().ConfigureAwait(true);
        long size = service_.GetSize();

        if (size > 0 && MessageBox.Show(
                $"Delete the search index ({FormatSize(size)})? Kept, it is used again when the option is switched on, after an update of what changed.",
                "Search index", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes) == MessageBoxResult.Yes)
        {
            service_.DeleteAll();
        }
    }

    private void IndexAll()
    {
        var repositories = Settings.Current.Repositories.ToList();
        service_.DeleteOthers(repositories);
        var selected = Settings.Current.Branch;
        string? branch = selected == Branch.Empty || string.IsNullOrEmpty(selected.Name) ? null : selected.ToString();

        foreach (var repository in repositories.Where(r => r.IsActiveRepository()))
            service_.Enqueue(repository, branch);
    }

    private async Task CancelAsync()
    {
        await service_.StopAsync().ConfigureAwait(true);

        // the next search queues the repositories it finds behind
        if (Settings.Current.UseSearchIndex)
            service_.Start();
    }

    private async Task RebuildAsync()
    {
        await service_.StopAsync().ConfigureAwait(true);
        service_.DeleteAll();
        Start();
    }

    private void ShowStatus()
    {
        var repositories = Settings.Current.Repositories.ToList();
        string text = !Settings.Current.UseSearchIndex
            ? "The search index is off. Switch it on in Settings → Search."
            : StatusText(repositories);

        MessageBox.Show(text, "Search index");
    }

    private string StatusText(List<Repository> repositories)
    {
        var lines = new List<string>
        {
            $"Size on disk: {FormatSize(service_.GetSize())}",
            $"Last update: {FormatUpdate(service_.GetLastUpdate(repositories))}",
            $"Folder: {service_.RootDirectory}",
        };

        if (service_.CurrentRepository is { } current)
            lines.Add($"Indexing {current.Name}, {TextFormat.Plural(service_.PendingCount, "repository", "repositories")} waiting");

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// The size and the last update, for the settings.
    /// </summary>
    public static string GetSummary(SearchIndexService service, IEnumerable<Repository> repositories)
    {
        long size = service.GetSize();
        return size == 0 ? "No index yet." : $"{FormatSize(size)} on disk, updated {FormatUpdate(service.GetLastUpdate(repositories))}.";
    }

    private static string FormatUpdate(DateTime? updatedAt) =>
        updatedAt is { } date ? Search.Result.LineBlame.Ago(new DateTimeOffset(date, TimeSpan.Zero), DateTimeOffset.UtcNow) : "never";

    internal static string FormatSize(long bytes) => bytes switch
    {
        < 1024 * 1024 => string.Create(CultureInfo.CurrentCulture, $"{bytes / 1024.0:0.#} kB"),
        < 1024L * 1024 * 1024 => string.Create(CultureInfo.CurrentCulture, $"{bytes / (1024.0 * 1024):0.#} MB"),
        _ => string.Create(CultureInfo.CurrentCulture, $"{bytes / (1024.0 * 1024 * 1024):0.##} GB"),
    };

    /// <summary>
    /// The progress comes from the thread of the work, often; the properties are updated once on the thread of the window.
    /// </summary>
    private void ScheduleUpdate()
    {
        lock (updateLock_)
        {
            if (updateScheduled_)
                return;

            updateScheduled_ = true;
        }

        dispatcher_.BeginInvoke(DispatcherPriority.Background, () =>
        {
            lock (updateLock_)
                updateScheduled_ = false;

            CurrentRepository = service_.CurrentRepository;
            PendingCount = service_.PendingCount;
            IsIndexing = service_.IsRunning && (CurrentRepository != null || PendingCount > 0);
        });
    }
}
