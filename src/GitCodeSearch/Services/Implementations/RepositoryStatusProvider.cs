using GitCodeSearch.Git;
using GitCodeSearch.Git.Implementations;
using GitCodeSearch.Model;
using GitCodeSearch.Utilities;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Services.Implementations;

internal sealed class RepositoryStatusProvider(IGitProcess gitProcess, ILogger<RepositoryStatusProvider> logger) : IRepositoryStatusProvider
{
    public async Task<RepositoryStatus?> GetStatusAsync(Repository repository, CancellationToken token = default)
    {
        try
        {
            List<string> lines = [];
            await foreach (string line in gitProcess.StreamLinesAsync(repository, ["--no-optional-locks", "status", "--porcelain=v2", "--branch"], cancellationToken: token)
                .ConfigureAwait(false))
            {
                lines.Add(line);
            }

            string? fetchHead = GetCommonGitDirectory(repository.Path) is string gitDirectory ? Path.Combine(gitDirectory, "FETCH_HEAD") : null;
            DateTime? lastFetch = File.Exists(fetchHead) ? File.GetLastWriteTime(fetchHead) : null;

            return RepositoryStatus.Parse(lines, lastFetch);
        }
        catch (Exception ex) when (GitProcess.IsGitFailure(ex) || ex is OperationCanceledException)
        {
            if (ex is not OperationCanceledException)
                logger.GetStatusFailed(repository.Path, ex);

            return null;
        }
        
    }

    /// <summary>
    /// The directory with the files shared by all worktrees of the repository, e.g. FETCH_HEAD; null when it cannot be found.
    /// </summary>
    internal static string? GetCommonGitDirectory(string path)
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
}