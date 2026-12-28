using GitCodeSearch.Utilities;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Model;

internal class Repository(string path, bool active) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public bool Active { get; set; } = active;

    public string Path { get; set; } = path;

    [JsonIgnore]
    public string Name { get; } = System.IO.Path.GetFileName(path);

    [JsonIgnore]
    public RepositoryStatus? Status
    {
        get;
        set
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status)));
        }
    }

    /// <summary>
    /// Why the last fetch of <see cref="Services.IRepositoryFetcher.FetchAllAsync"/> failed, null when it succeeded or there was none.
    /// </summary>
    [JsonIgnore]
    public string? FetchError
    {
        get;
        set
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FetchError)));
        }
    }

    public bool IsActiveRepository()
    {
        if (!Active)
            return false;
        if (string.IsNullOrEmpty(Path))
            return false;
        return IsGitRepository(Path);
    }

    /// <summary>
    /// A repository has a .git directory; a worktree or a submodule has a .git file pointing to its git directory.
    /// </summary>
    public static bool IsGitRepository(string? path)
    {
        if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
            return false;

        string dotGit = System.IO.Path.Combine(path, ".git");
        return Directory.Exists(dotGit) || File.Exists(dotGit);
    }

    /// <summary>
    /// The directory with the files shared by all worktrees of the repository, e.g. FETCH_HEAD; null when it cannot be found.
    /// </summary>
    public static string? GetCommonGitDirectory(string path)
    {
        try
        {
            string dotGit = System.IO.Path.Combine(path, ".git");

            if (Directory.Exists(dotGit))
                return dotGit;

            if (!File.Exists(dotGit))
                return null;

            // "gitdir: <path>", the path may be relative to the working tree
            const string Prefix = "gitdir:";
            string content = File.ReadAllText(dotGit).Trim();
            if (!content.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
                return null;

            string gitDirectory = System.IO.Path.GetFullPath(content[Prefix.Length..].Trim(), path);

            // a worktree names the git directory of the main working tree in its commondir file, a submodule has none
            string commonDirFile = System.IO.Path.Combine(gitDirectory, "commondir");
            return File.Exists(commonDirFile)
                ? System.IO.Path.GetFullPath(File.ReadAllText(commonDirFile).Trim(), gitDirectory)
                : gitDirectory;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    public async Task<RepositoryStatus?> GetStatusAsync(CancellationToken token)
    {
        List<string> lines = [];
        await foreach (string line in GitProcess.RunLinesAsync(this, ["--no-optional-locks", "status", "--porcelain=v2", "--branch"], cancellationToken: token)
            .ConfigureAwait(false))
        {
            lines.Add(line);
        }

        string? fetchHead = GetCommonGitDirectory(Path) is string gitDirectory ? System.IO.Path.Combine(gitDirectory, "FETCH_HEAD") : null;
        DateTime? lastFetch = File.Exists(fetchHead) ? File.GetLastWriteTime(fetchHead) : null;

        return RepositoryStatus.Parse(lines, lastFetch);
    }

    /// <summary>
    /// Whether a remote branch contains the commit, so the remote repository has a page for it; false for a commit not pushed yet.
    /// </summary>
    /// <param name="hash">The full hash of the commit: it does not look like an option.</param>
    public async Task<bool> IsOnRemoteBranchAsync(string hash, CancellationToken token = default)
    {
        await foreach (string _ in GitProcess.RunLinesAsync(this, ["branch", "-r", "--contains", hash], cancellationToken: token)
            .ConfigureAwait(false))
        {
            return true;
        }

        return false;
    }

    public async IAsyncEnumerable<string> GetBranchesAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (string line in GitProcess.RunLinesAsync(this, ["branch", "-r"], cancellationToken: cancellationToken)
            .ConfigureAwait(false))
        {
            if (line.Contains(" -> ", StringComparison.Ordinal))
                continue;

            yield return line.Trim();
        }

        // the lines of a cancelled git just end, the branches read so far are not all of them
        cancellationToken.ThrowIfCancellationRequested();
    }
}
