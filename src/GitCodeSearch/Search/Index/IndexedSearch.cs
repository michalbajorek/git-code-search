using GitCodeSearch.Model;
using GitCodeSearch.Search.Provider;
using GitCodeSearch.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Search.Index;

/// <summary>
/// A search of file content through the index: the index names the files which may match, and git grep searches only those,
/// so the results are exactly those of a search of all files. In the working tree the files changed since HEAD,
/// which the index has not, are searched too.
/// </summary>
internal static class IndexedSearch
{
    /// <summary>
    /// When the index is used.
    /// </summary>
    /// <param name="MinFiles">A revision with fewer files is searched by git grep alone: it is as fast as the git which the index needs besides.</param>
    /// <param name="MaxPaths">Above this many files to search the index saves little: git grep searches all files with one process,
    /// the paths would take several.</param>
    /// <param name="MaxShare">Neither above this share of all files.</param>
    internal sealed record Limits(int MinFiles, int MaxPaths, double MaxShare)
    {
        public static Limits Default { get; } = new(1_000, 2_000, 0.25);

        /// <summary>
        /// The index is always used, for tests of small repositories.
        /// </summary>
        public static Limits None { get; } = new(0, int.MaxValue, 1.0);
    }

    /// <summary>
    /// The length of the paths given to one git grep: Windows takes a command line of at most 32767 characters.
    /// </summary>
    private const int MaxArgumentsLength = 24_000;

    /// <summary>
    /// The providers which search the files the index finds, one per part of the paths; empty when no file can match.
    /// Null when the index cannot help: the expression has no trigram, or the revision is not indexed at its commit,
    /// in which case its update is queued; the search then runs on all files.
    /// </summary>
    public static async Task<IReadOnlyList<FileContentSearchProvider>?> CreateProvidersAsync(SearchIndexService service, FileContentSearchQuery query,
        CancellationToken cancellationToken, Limits? limits = null)
    {
        limits ??= Limits.Default;
        var trigrams = TrigramQuery.GetRequiredTrigrams(query.Expression, query.IsRegex, query.IsCaseSensitive);

        if (trigrams == null)
            return null;

        var repository = query.Repository;
        bool isWorkingTree = query.Branch == Branch.Empty;
        string revision = isWorkingTree ? RepositoryIndex.Head : query.Branch.ToString();
        var index = service.GetIndex(repository);

        if (index.GetFileCount(revision) is int known && known < limits.MinFiles)
            return null;

        // both at once: each git takes a while to start
        var commitTask = RepositoryIndex.ResolveCommitAsync(repository, revision, cancellationToken);
        var changedTask = isWorkingTree ? GetChangedPathsAsync(repository, cancellationToken) : Task.FromResult(Enumerable.Empty<string>());
        await Task.WhenAll(commitTask, changedTask).ConfigureAwait(false);
        string? commit = await commitTask.ConfigureAwait(false);
        var changed = await changedTask.ConfigureAwait(false);

        // a branch the repository has not: git grep reports it
        if (commit == null)
            return null;

        var candidates = await Task.Run(() => index.FindCandidatePaths(revision, commit, trigrams), cancellationToken).ConfigureAwait(false);

        if (candidates is not var (paths, fileCount))
        {
            service.Enqueue(repository, isWorkingTree ? null : revision);
            return null;
        }

        if (fileCount < limits.MinFiles || paths.Count > fileCount * limits.MaxShare)
            return null;

        paths.UnionWith(changed);
        var patterns = FilePatterns.Split(query.Pattern).ToList();

        if (paths.Count > 0 && patterns.Count > 0 && !patterns.All(p => p == "*"))
            paths.IntersectWith(await ListFilesAsync(repository, isWorkingTree ? null : commit, patterns, cancellationToken).ConfigureAwait(false));

        if (paths.Count > limits.MaxPaths)
            return null;

        // git grep writes the files in this order whatever the order of the pathspecs, the parts keep it
        return [.. Split(paths.Order(StringComparer.Ordinal)).Select(part => new FileContentSearchProvider(query, part))];
    }

    private static IEnumerable<List<string>> Split(IEnumerable<string> paths)
    {
        var part = new List<string>();
        int length = 0;

        foreach (string path in paths)
        {
            // a pathspec of this exact path: a name such as "*.cs" or ":x" is no pattern
            string pathspec = ":(literal)" + path;

            if (part.Count > 0 && length + pathspec.Length + 3 > MaxArgumentsLength)
            {
                yield return part;
                part = [];
                length = 0;
            }

            part.Add(pathspec);
            length += pathspec.Length + 3;
        }

        if (part.Count > 0)
            yield return part;
    }

    /// <summary>
    /// The files whose content in the working tree or the staging area differs from HEAD, also those added and deleted.
    /// </summary>
    private static async Task<IEnumerable<string>> GetChangedPathsAsync(Repository repository, CancellationToken cancellationToken)
    {
        var (output, error) = await GitProcess.RunBytesAsync(repository, ["diff", "--name-only", "-z", "--no-renames", "--no-ext-diff", "HEAD", "--"], cancellationToken)
            .ConfigureAwait(false);

        if (!string.IsNullOrEmpty(error))
            throw new System.IO.IOException($"git diff failed: {error.Trim()}");

        return RepositoryIndex.SplitNul(output);
    }

    /// <summary>
    /// The files which match the file filter, by git itself, so a pattern means what it means to git grep:
    /// those of the staging area for the working tree, those of <paramref name="commit"/> otherwise.
    /// </summary>
    private static async Task<IEnumerable<string>> ListFilesAsync(Repository repository, string? commit, List<string> patterns, CancellationToken cancellationToken)
    {
        List<string> arguments = commit == null ? ["ls-files", "-z", "--"] : ["ls-files", "-z", $"--with-tree={commit}", "--"];
        var (output, error) = await GitProcess.RunBytesAsync(repository, [.. arguments, .. patterns], cancellationToken)
            .ConfigureAwait(false);

        if (!string.IsNullOrEmpty(error))
            throw new System.IO.IOException($"git ls-files failed: {error.Trim()}");

        return RepositoryIndex.SplitNul(output);
    }
}
