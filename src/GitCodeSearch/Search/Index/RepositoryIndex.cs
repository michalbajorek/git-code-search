using GitCodeSearch.Model;
using GitCodeSearch.Utilities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Search.Index;

/// <summary>
/// The index of one repository, in a folder of its own: the files (path and blob) of the indexed revisions,
/// "HEAD" for the working tree and the branches searched lately, and the segments with the trigrams of their blobs.
/// A blob is indexed once, however many revisions and paths have it. An update indexes only the blobs which are new;
/// when more than half of the indexed blobs are in no indexed revision any more, it indexes all again.
/// </summary>
internal sealed class RepositoryIndex : IDisposable
{
    /// <summary>
    /// The revision of the working tree; its changes are searched by git grep, see <see cref="IndexedSearch"/>.
    /// </summary>
    public const string Head = "HEAD";

    /// <summary>
    /// How many branches are kept indexed besides <see cref="Head"/>, the ones searched last.
    /// </summary>
    public const int MaxBranches = 3;

    /// <summary>
    /// A segment is written after this much content, which bounds the memory an update takes.
    /// </summary>
    private const long SegmentContentSize = 64L * 1024 * 1024;

    private const string ManifestName = "manifest.json";

    private readonly Lock lock_ = new();
    private readonly long maxFileSize_;
    private Manifest manifest_;
    private List<IndexSegment> segments_ = [];
    private readonly Dictionary<string, Dictionary<string, List<string>>> pathsByBlob_ = [];

    private RepositoryIndex(Repository repository, string directory, long maxFileSize, Manifest manifest)
    {
        Repository = repository;
        Directory = directory;
        maxFileSize_ = maxFileSize;
        manifest_ = manifest;
    }

    public Repository Repository { get; }

    public string Directory { get; }

    /// <summary>
    /// When the index was last brought up to date, null before.
    /// </summary>
    public DateTime? UpdatedAt => manifest_.UpdatedAt;

    /// <summary>
    /// The number of blobs whose content was read by the last update, for tests.
    /// </summary>
    internal int LastUpdateBlobCount { get; private set; }

    /// <summary>
    /// Opens the index in <paramref name="directory"/>; one which cannot be read is started anew.
    /// </summary>
    public static RepositoryIndex Open(Repository repository, string directory, long maxFileSize)
    {
        var manifest = ReadManifest(directory, repository);
        var index = new RepositoryIndex(repository, directory, maxFileSize, manifest);
        var segments = new List<IndexSegment>();

        try
        {
            foreach (string name in manifest.Segments)
                segments.Add(IndexSegment.Open(System.IO.Path.Combine(directory, name)));

            index.segments_ = segments;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"The index of {repository.Path} is started anew: {ex.Message}");
            DisposeSegments(segments);
            index.manifest_ = new Manifest { RepositoryPath = repository.Path, NextSegment = manifest.NextSegment };
        }

        return index;
    }

    private static Manifest ReadManifest(string directory, Repository repository)
    {
        try
        {
            string path = System.IO.Path.Combine(directory, ManifestName);

            if (File.Exists(path))
            {
                var manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllText(path));

                if (manifest?.Version == Manifest.CurrentVersion)
                    return manifest;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"The manifest of the index of {repository.Path} cannot be read: {ex.Message}");
        }

        return new Manifest { RepositoryPath = repository.Path };
    }

    /// <summary>
    /// The commit of a revision in the index, null when it is not indexed.
    /// </summary>
    public string? GetIndexedCommit(string revision)
    {
        lock (lock_)
            return manifest_.Revisions.TryGetValue(revision, out var indexed) ? indexed.Commit : null;
    }

    /// <summary>
    /// The size of the files of the index in bytes.
    /// </summary>
    public long Size
    {
        get
        {
            try
            {
                return new DirectoryInfo(Directory).EnumerateFiles().Sum(file => file.Length);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return 0;
            }
        }
    }

    /// <summary>
    /// The number of files of a revision when it was last indexed, null when it is not indexed.
    /// </summary>
    public int? GetFileCount(string revision)
    {
        lock (lock_)
            return manifest_.Revisions.TryGetValue(revision, out var indexed) ? indexed.FileCount : null;
    }

    /// <summary>
    /// The paths in <paramref name="revision"/> of the files which may match: those which have all the trigrams,
    /// or are not indexed; and the number of all its files. Null when the revision is not indexed at <paramref name="commit"/>.
    /// </summary>
    public (HashSet<string> Paths, int FileCount)? FindCandidatePaths(string revision, string commit, IReadOnlyList<int> trigrams)
    {
        lock (lock_)
        {
            if (!manifest_.Revisions.TryGetValue(revision, out var indexed) || indexed.Commit != commit)
                return null;

            var pathsByBlob = GetPathsByBlob(indexed);

            if (pathsByBlob == null)
                return null;

            var paths = new HashSet<string>(StringComparer.Ordinal);

            foreach (var segment in segments_)
            {
                foreach (int id in segment.FindCandidates(trigrams))
                {
                    if (pathsByBlob.TryGetValue(segment.Blobs[id], out var blobPaths))
                        paths.UnionWith(blobPaths);
                }
            }

            return (paths, indexed.FileCount);
        }
    }

    private Dictionary<string, List<string>>? GetPathsByBlob(IndexedRevision indexed)
    {
        if (pathsByBlob_.TryGetValue(indexed.TreeFile, out var cached))
            return cached;

        var tree = ReadTree(System.IO.Path.Combine(Directory, indexed.TreeFile));

        if (tree == null)
            return null;

        var pathsByBlob = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        foreach (var (path, blob) in tree)
        {
            if (!pathsByBlob.TryGetValue(blob, out var paths))
            {
                paths = [];
                pathsByBlob.Add(blob, paths);
            }

            paths.Add(path);
        }

        pathsByBlob_[indexed.TreeFile] = pathsByBlob;
        return pathsByBlob;
    }

    /// <summary>
    /// Brings the index up to date with <see cref="Head"/> and the branches: those indexed before and <paramref name="branch"/>,
    /// at most <see cref="MaxBranches"/>, the ones searched last. A revision git cannot resolve is left out.
    /// </summary>
    /// <returns>Whether anything was indexed.</returns>
    public async Task<bool> UpdateAsync(string? branch, CancellationToken cancellationToken)
    {
        LastUpdateBlobCount = 0;
        Manifest old;

        lock (lock_)
            old = manifest_;

        var now = DateTime.UtcNow;
        var wanted = old.Revisions
            .Where(r => r.Key != Head && r.Key != branch)
            .OrderByDescending(r => r.Value.UsedAt)
            .Take(string.IsNullOrEmpty(branch) ? MaxBranches : MaxBranches - 1)
            .Select(r => r.Key)
            .Prepend(Head)
            .ToList();

        if (!string.IsNullOrEmpty(branch))
            wanted.Add(branch);

        var revisions = new Dictionary<string, IndexedRevision>(StringComparer.Ordinal);
        var trees = new Dictionary<string, List<(string Path, string Blob)>>(StringComparer.Ordinal);
        bool changed = false;

        foreach (string revision in wanted)
        {
            string? commit = await ResolveCommitAsync(Repository, revision, cancellationToken).ConfigureAwait(false);

            if (commit == null)
            {
                changed |= old.Revisions.ContainsKey(revision);
                continue;
            }

            var usedAt = revision == branch ? now : old.Revisions.GetValueOrDefault(revision)?.UsedAt ?? now;

            if (old.Revisions.TryGetValue(revision, out var indexed) && indexed.Commit == commit
                && ReadTree(System.IO.Path.Combine(Directory, indexed.TreeFile)) is { } oldTree)
            {
                revisions[revision] = indexed with { UsedAt = usedAt };
                trees[revision] = oldTree;
                continue;
            }

            changed = true;
            var tree = await ListTreeAsync(Repository, commit, cancellationToken).ConfigureAwait(false);
            trees[revision] = tree;
            revisions[revision] = new IndexedRevision(commit, TreeFileName(commit), usedAt, tree.Count);
        }

        changed |= old.Revisions.Keys.Any(r => !revisions.ContainsKey(r));

        if (!changed)
        {
            lock (lock_)
                manifest_ = old with { Revisions = revisions, UpdatedAt = now };

            WriteManifest(manifest_);
            return false;
        }

        var live = trees.Values.SelectMany(t => t).Select(e => e.Blob).ToHashSet(StringComparer.Ordinal);
        List<IndexSegment> oldSegments;

        lock (lock_)
            oldSegments = [.. segments_];

        var known = oldSegments.SelectMany(s => s.Blobs).ToHashSet(StringComparer.Ordinal);
        int garbage = known.Count(blob => !live.Contains(blob));
        bool rebuild = garbage > live.Count / 2 && garbage > 0;
        var missing = live.Where(blob => rebuild || !known.Contains(blob)).Order(StringComparer.Ordinal).ToList();

        System.IO.Directory.CreateDirectory(Directory);
        var newSegments = await IndexBlobsAsync(missing, old.NextSegment, cancellationToken).ConfigureAwait(false);

        foreach (var (revision, indexed) in revisions)
        {
            string treePath = System.IO.Path.Combine(Directory, indexed.TreeFile);

            if (!File.Exists(treePath))
                WriteTree(treePath, trees[revision]);
        }

        var keptSegments = rebuild ? [] : oldSegments;
        var manifest = new Manifest
        {
            RepositoryPath = Repository.Path,
            Segments = [.. keptSegments.Concat(newSegments).Select(s => System.IO.Path.GetFileName(s.Path))],
            NextSegment = old.NextSegment + newSegments.Count,
            Revisions = revisions,
            UpdatedAt = now,
        };

        WriteManifest(manifest);

        lock (lock_)
        {
            manifest_ = manifest;
            segments_ = [.. keptSegments, .. newSegments];
            pathsByBlob_.Clear();
        }

        if (rebuild)
            DisposeSegments(oldSegments, delete: true);

        DeleteUnusedTrees(manifest);
        return true;
    }

    private async Task<List<IndexSegment>> IndexBlobsAsync(List<string> blobs, int firstSegment, CancellationToken cancellationToken)
    {
        var segments = new List<IndexSegment>();

        if (blobs.Count == 0)
            return segments;

        var collector = new Trigrams.Collector();
        var builder = new IndexSegment.Builder(collector);
        int next = firstSegment;

        try
        {
            await foreach (var (blob, content) in GitProcess.ReadBlobsAsync(Repository, blobs, maxFileSize_, cancellationToken).ConfigureAwait(false))
            {
                if (content == null || IsLfsPointer(content))
                {
                    builder.AddUnindexed(blob);
                }
                else
                {
                    builder.Add(blob, content);
                    LastUpdateBlobCount++;
                }

                if (builder.ContentSize >= SegmentContentSize)
                {
                    segments.Add(WriteSegment(builder, next++));
                    builder = new IndexSegment.Builder(collector);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (builder.BlobCount > 0)
                segments.Add(WriteSegment(builder, next));

            return segments;
        }
        catch
        {
            DisposeSegments(segments, delete: true);
            throw;
        }
    }

    /// <summary>
    /// Whether a blob is the pointer of a file kept in Git LFS: the working tree has the real content, which git grep searches,
    /// so the blob says nothing of what may match and is a candidate of every search.
    /// </summary>
    internal static bool IsLfsPointer(ReadOnlySpan<byte> content) =>
        content.Length < 1024 && content.StartsWith("version https://git-lfs.github.com/spec/v1"u8);

    private IndexSegment WriteSegment(IndexSegment.Builder builder, int number)
    {
        string path = System.IO.Path.Combine(Directory, string.Create(CultureInfo.InvariantCulture, $"segment-{number:D6}.bin"));
        builder.Write(path);
        return IndexSegment.Open(path);
    }

    private static string TreeFileName(string commit) => $"tree-{commit}.bin";

    /// <summary>
    /// The commit of a revision, null when git cannot resolve it, e.g. a branch the repository has not.
    /// </summary>
    internal static async Task<string?> ResolveCommitAsync(Repository repository, string revision, CancellationToken cancellationToken)
    {
        var (output, error) = await GitProcess.RunWithErrorAsync(repository, ["rev-parse", "--verify", "--quiet", "--end-of-options", revision + "^{commit}"],
            cancellationToken: cancellationToken).ConfigureAwait(false);
        string commit = output.Trim();
        return string.IsNullOrEmpty(error) && commit.Length >= 40 && commit.All(char.IsAsciiHexDigit) ? commit : null;
    }

    /// <summary>
    /// The files of a commit with their blobs; a submodule is no file of it.
    /// </summary>
    private static async Task<List<(string Path, string Blob)>> ListTreeAsync(Repository repository, string commit, CancellationToken cancellationToken)
    {
        var (output, error) = await GitProcess.RunBytesAsync(repository, ["ls-tree", "-r", "-z", "--full-tree", "--end-of-options", commit], cancellationToken)
            .ConfigureAwait(false);

        if (!string.IsNullOrEmpty(error))
            throw new IOException($"git ls-tree failed: {error.Trim()}");

        var tree = new List<(string, string)>();

        // "<mode> <type> <blob>\t<path>\0"
        foreach (var entry in SplitNul(output))
        {
            int tab = entry.IndexOf('\t', StringComparison.Ordinal);

            if (tab < 0)
                continue;

            var parts = entry[..tab].Split(' ');

            if (parts.Length == 3 && parts[1] == "blob")
                tree.Add((entry[(tab + 1)..], parts[2]));
        }

        return tree;
    }

    /// <summary>
    /// The entries of output separated by NUL (-z), as UTF-8.
    /// </summary>
    internal static IEnumerable<string> SplitNul(byte[] output)
    {
        int start = 0;

        for (int i = 0; i < output.Length; i++)
        {
            if (output[i] == 0)
            {
                if (i > start)
                    yield return Encoding.UTF8.GetString(output, start, i - start);

                start = i + 1;
            }
        }

        if (start < output.Length)
            yield return Encoding.UTF8.GetString(output, start, output.Length - start);
    }

    private static void WriteTree(string path, List<(string Path, string Blob)> tree)
    {
        string temporary = path + ".tmp";

        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024))
        using (var writer = new BinaryWriter(stream, Encoding.UTF8))
        {
            writer.Write(tree.Count);

            foreach (var (file, blob) in tree)
            {
                writer.Write(file);
                writer.Write(blob);
            }
        }

        File.Move(temporary, path, overwrite: true);
    }

    private static List<(string Path, string Blob)>? ReadTree(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 64 * 1024);
            using var reader = new BinaryReader(stream, Encoding.UTF8);
            int count = reader.ReadInt32();
            var tree = new List<(string, string)>(count);

            for (int i = 0; i < count; i++)
                tree.Add((reader.ReadString(), reader.ReadString()));

            return tree;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void WriteManifest(Manifest manifest)
    {
        System.IO.Directory.CreateDirectory(Directory);
        string path = System.IO.Path.Combine(Directory, ManifestName);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(manifest));
        File.Move(path + ".tmp", path, overwrite: true);
    }

    private void DeleteUnusedTrees(Manifest manifest)
    {
        var used = manifest.Revisions.Values.Select(r => r.TreeFile).ToHashSet(StringComparer.OrdinalIgnoreCase);

        try
        {
            foreach (string file in System.IO.Directory.EnumerateFiles(Directory, "tree-*.bin"))
            {
                if (!used.Contains(System.IO.Path.GetFileName(file)))
                    File.Delete(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to delete an old tree of the index: {ex.Message}");
        }
    }

    private static void DisposeSegments(IEnumerable<IndexSegment> segments, bool delete = false)
    {
        foreach (var segment in segments)
        {
            segment.Dispose();

            if (!delete)
                continue;

            try
            {
                File.Delete(segment.Path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to delete {segment.Path}: {ex.Message}");
            }
        }
    }

    public void Dispose()
    {
        lock (lock_)
        {
            DisposeSegments(segments_);
            segments_ = [];
            // without segments no revision is indexed: a search which still holds this index reads all files, it does not find none
            manifest_ = new Manifest { RepositoryPath = Repository.Path };
            pathsByBlob_.Clear();
        }
    }

    internal sealed record IndexedRevision(string Commit, string TreeFile, DateTime UsedAt, int FileCount);

    internal sealed record Manifest
    {
        public const int CurrentVersion = 1;

        public int Version { get; init; } = CurrentVersion;

        /// <summary>
        /// The repository the index is of, by which an index of a repository no longer in the settings is found.
        /// </summary>
        public string RepositoryPath { get; init; } = string.Empty;

        public List<string> Segments { get; init; } = [];

        public int NextSegment { get; init; }

        public Dictionary<string, IndexedRevision> Revisions { get; init; } = [];

        public DateTime? UpdatedAt { get; init; }
    }
}
