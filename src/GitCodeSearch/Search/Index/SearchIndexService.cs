using GitCodeSearch.Model;
using GitCodeSearch.Utilities;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace GitCodeSearch.Search.Index;

/// <summary>
/// The indexes of the repositories (<see cref="RepositoryIndex"/>) and the work in the background which brings them up to date,
/// one repository after another. Used only when <see cref="Settings.UseSearchIndex"/> is on.
/// </summary>
internal sealed class SearchIndexService : IDisposable
{
    /// <summary>
    /// Files larger than this are not indexed: every search reads them, as Zoekt does.
    /// </summary>
    public const long DefaultMaxFileSize = 1024 * 1024;

    private readonly Lock lock_ = new();
    private readonly Dictionary<string, RepositoryIndex> indexes_ = new(StringComparer.OrdinalIgnoreCase);
    private readonly long maxFileSize_;
    private Channel<(Repository Repository, string? Branch)>? queue_;
    private CancellationTokenSource? cancellation_;
    private Task? worker_;
    private int pending_;

    public SearchIndexService(string rootDirectory, long maxFileSize = DefaultMaxFileSize)
    {
        RootDirectory = rootDirectory;
        maxFileSize_ = maxFileSize;
    }

    // before Instance, which it makes
    public static string DefaultRootDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GitCodeSearch", "index");

    public static SearchIndexService Instance { get; } = new(DefaultRootDirectory);

    public string RootDirectory { get; }

    /// <summary>
    /// Raised on the thread of the work when it starts or ends a repository.
    /// </summary>
    public event EventHandler? ProgressChanged;

    /// <summary>
    /// The repository being indexed, null when none is.
    /// </summary>
    public Repository? CurrentRepository { get; private set; }

    /// <summary>
    /// The repositories waiting, the current one included.
    /// </summary>
    public int PendingCount => Volatile.Read(ref pending_);

    public bool IsRunning
    {
        get
        {
            lock (lock_)
                return worker_ != null;
        }
    }

    /// <summary>
    /// The index of a repository, opened at its first use.
    /// </summary>
    public RepositoryIndex GetIndex(Repository repository)
    {
        lock (lock_)
        {
            if (!indexes_.TryGetValue(repository.Path, out var index))
            {
                index = RepositoryIndex.Open(repository, GetDirectory(repository), maxFileSize_);
                indexes_.Add(repository.Path, index);
            }

            return index;
        }
    }

    /// <summary>
    /// The folder of the index of a repository: a hash of its path, which may be long or have characters a folder name cannot.
    /// </summary>
    public string GetDirectory(Repository repository)
    {
        string path = Path.GetFullPath(repository.Path).TrimEnd('\\', '/').ToUpperInvariant();
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..16];
        return Path.Combine(RootDirectory, hash);
    }

    /// <summary>
    /// Starts the work in the background; it waits for repositories, see <see cref="Enqueue"/>.
    /// </summary>
    public void Start()
    {
        lock (lock_)
        {
            if (worker_ != null)
                return;

            queue_ = Channel.CreateUnbounded<(Repository, string?)>(new UnboundedChannelOptions { SingleReader = true });
            cancellation_ = new CancellationTokenSource();
            var queue = queue_;
            var token = cancellation_.Token;
            worker_ = Task.Run(() => WorkAsync(queue, token), CancellationToken.None);
        }
    }

    /// <summary>
    /// Stops the work; the index stays as the last complete update left it.
    /// </summary>
    /// <returns>The end of the work, which kills the git it runs.</returns>
    public async Task StopAsync()
    {
        Task? worker;
        CancellationTokenSource? cancellation;

        lock (lock_)
        {
            worker = worker_;
            cancellation = cancellation_;
            queue_?.Writer.TryComplete();
            worker_ = null;
            queue_ = null;
        }

        if (cancellation != null)
            await cancellation.CancelAsync().ConfigureAwait(false);

        Interlocked.Exchange(ref pending_, 0);
        ProgressChanged?.Invoke(this, EventArgs.Empty);

        if (worker != null)
            await worker.ConfigureAwait(false);
    }

    /// <summary>
    /// Brings the index of a repository up to date in the background, with <paramref name="branch"/> besides its HEAD.
    /// Nothing happens unless the work was started.
    /// </summary>
    public void Enqueue(Repository repository, string? branch = null)
    {
        Channel<(Repository, string?)>? queue;

        lock (lock_)
            queue = queue_;

        if (queue != null && queue.Writer.TryWrite((repository, branch)))
        {
            Interlocked.Increment(ref pending_);
            ProgressChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1031:Do not catch general exception types",
        Justification = "A failed update of one repository must not end the work, which StopAsync would then rethrow.")]
    private async Task WorkAsync(Channel<(Repository Repository, string? Branch)> queue, CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var (repository, branch) in queue.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                CurrentRepository = repository;
                ProgressChanged?.Invoke(this, EventArgs.Empty);

                try
                {
                    if (Repository.IsGitRepository(repository.Path))
                        await GetIndex(repository).UpdateAsync(branch, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // e.g. the stream of a git killed by Cancel: the work goes on with the next repository
                    System.Diagnostics.Debug.WriteLine($"Indexing {repository.Path} failed: {ex.Message}");
                }
                finally
                {
                    CurrentRepository = null;
                    Interlocked.Decrement(ref pending_);
                    ProgressChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>
    /// The size of all indexes in bytes.
    /// </summary>
    public long GetSize()
    {
        try
        {
            var root = new DirectoryInfo(RootDirectory);
            return root.Exists ? root.EnumerateFiles("*", SearchOption.AllDirectories).Sum(file => file.Length) : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>
    /// When an index of one of the repositories was last brought up to date, null when none was.
    /// </summary>
    public DateTime? GetLastUpdate(IEnumerable<Repository> repositories) =>
        repositories.Where(r => !string.IsNullOrWhiteSpace(r.Path) && Directory.Exists(GetDirectory(r))).Select(r => GetIndex(r).UpdatedAt).Max();

    /// <summary>
    /// Deletes all indexes, e.g. when the option is switched off; the work must be stopped.
    /// </summary>
    public void DeleteAll()
    {
        CloseAll();

        try
        {
            if (Directory.Exists(RootDirectory))
                Directory.Delete(RootDirectory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to delete the search index: {ex.Message}");
        }
    }

    /// <summary>
    /// Deletes the index of a repository which cannot be read, e.g. a damaged file, and queues it to be built anew.
    /// </summary>
    public void Rebuild(Repository repository)
    {
        string directory = GetDirectory(repository);

        lock (lock_)
        {
            if (indexes_.Remove(repository.Path, out var index))
                index.Dispose();
        }

        try
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to delete {directory}: {ex.Message}");
        }

        Enqueue(repository);
    }

    /// <summary>
    /// Deletes the indexes of the repositories which are not in <paramref name="repositories"/> any more.
    /// </summary>
    public void DeleteOthers(IEnumerable<Repository> repositories)
    {
        if (!Directory.Exists(RootDirectory))
            return;

        // a repository without a path has no index, and GetFullPath throws for it
        var kept = repositories.Where(r => !string.IsNullOrWhiteSpace(r.Path)).Select(GetDirectory).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (string directory in Directory.EnumerateDirectories(RootDirectory))
        {
            if (kept.Contains(directory))
                continue;

            lock (lock_)
            {
                foreach (var stale in indexes_.Where(i => string.Equals(i.Value.Directory, directory, StringComparison.OrdinalIgnoreCase)).ToList())
                {
                    stale.Value.Dispose();
                    indexes_.Remove(stale.Key);
                }
            }

            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to delete {directory}: {ex.Message}");
            }
        }
    }

    private void CloseAll()
    {
        lock (lock_)
        {
            foreach (var index in indexes_.Values)
                index.Dispose();

            indexes_.Clear();
        }
    }

    /// <summary>
    /// At the end of the application: cancels the work, which kills the git it runs, without waiting for it.
    /// </summary>
    public void Dispose()
    {
        lock (lock_)
        {
            queue_?.Writer.TryComplete();
            cancellation_?.Cancel();
            cancellation_?.Dispose();
            cancellation_ = null;
            worker_ = null;
            queue_ = null;
        }

        CloseAll();
    }
}
