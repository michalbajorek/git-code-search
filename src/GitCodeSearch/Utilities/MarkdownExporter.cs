using GitCodeSearch.Model;
using GitCodeSearch.Search;
using GitCodeSearch.Search.Result;
using GitCodeSearch.Services;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GitCodeSearch.Utilities;

/// <summary>
/// Writes search results as Markdown, a table per repository with links to the files and commits in the remote service.
/// </summary>
internal class MarkdownExporter
{
    private const int MaxCodeLength = 200;

    private readonly IRemoteRepositoryProvider _remoteRepositoryProvider;
    private readonly Dictionary<SearchQuery, Task<Remote?>> _remotes = [];
    private readonly StringBuilder _builder = new();

    private record Remote(Branch Branch, RemoteRepository Repository);

    private MarkdownExporter(IRemoteRepositoryProvider remoteRepositoryProvider)
    {
        _remoteRepositoryProvider = remoteRepositoryProvider;
    }

    public static async Task<string> ExportAsync(IRemoteRepositoryProvider remoteRepositoryProvider, string search, string author, IReadOnlyList<ISearchResult> results)
    {
        var exporter = new MarkdownExporter(remoteRepositoryProvider);
        await exporter.WriteAsync(search, author, results)
            .ConfigureAwait(false);
        return exporter._builder.ToString();
    }

    private async Task WriteAsync(string search, string author, IReadOnlyList<ISearchResult> results)
    {
        var groups = results.GroupBy(GetRepository).ToList();
        int count = results.Count(r => r is FileContentSearchResult or CommitMessageSearchResult);

        _builder.AppendLine(string.IsNullOrEmpty(search) ? "# Search results" : $"# Search results for {CodeSpan(search)}");
        _builder.AppendLine();

        if (!string.IsNullOrEmpty(author))
            _builder.AppendLine(CultureInfo.InvariantCulture, $"- Author: {Escape(author)}");

        if (GetQuery(results.Count > 0 ? results[0] : null) is SearchQuery query)
            _builder.AppendLine(CultureInfo.InvariantCulture, $"- Branch: {Escape(query.Branch)}");

        _builder.AppendLine(CultureInfo.InvariantCulture, $"- Results: {count} in {groups.Count} {(groups.Count == 1 ? "repository" : "repositories")}");
        _builder.AppendLine(CultureInfo.InvariantCulture, $"- Exported: {DateTime.Now:yyyy-MM-dd HH:mm}");
        _builder.AppendLine();

        foreach (var group in groups)
        {
            _builder.AppendLine(CultureInfo.InvariantCulture, $"## {Escape(group.Key?.Name ?? "Other")}");
            _builder.AppendLine();

            var otherResults = group.Where(r => r is not FileContentSearchResult and not CommitMessageSearchResult).ToList();

            foreach (var result in otherResults)
            {
                _builder.AppendLine(CultureInfo.InvariantCulture, $"- {Escape(result.ToString() ?? string.Empty)}");
            }

            // without the blank line a following table would continue the list
            if (otherResults.Count > 0)
                _builder.AppendLine();

            await WriteTableAsync(group.OfType<FileContentSearchResult>().ToList())
                .ConfigureAwait(false);
            await WriteTableAsync(group.OfType<CodeHistorySearchResult>().ToList())
                .ConfigureAwait(false);
            await WriteTableAsync(group.OfType<CommitMessageSearchResult>().Where(r => r is not CodeHistorySearchResult).ToList())
                .ConfigureAwait(false);
        }
    }

    private async Task WriteTableAsync(List<FileContentSearchResult> results)
    {
        if (results.Count == 0)
            return;

        _builder.AppendLine("| File | Line | Code |");
        _builder.AppendLine("| --- | ---: | --- |");

        foreach (var result in results)
        {
            var remote = await GetRemoteAsync(result.Query)
                .ConfigureAwait(false);
            string? url = remote == null ? null : result.GetFileRemotePath(remote.Repository, remote.Branch);

            _builder.AppendLine(CultureInfo.InvariantCulture, $"| {Link(result.Path, url)} | {result.Line} | {CodeCell(result.Text)} |");
        }

        _builder.AppendLine();
    }

    private async Task WriteTableAsync(List<CodeHistorySearchResult> results)
    {
        if (results.Count == 0)
            return;

        _builder.AppendLine("| Commit | Date | Author | Change | File | Message |");
        _builder.AppendLine("| --- | --- | --- | :---: | --- | --- |");

        foreach (var result in results)
        {
            var remote = await GetRemoteAsync(result.Query)
                .ConfigureAwait(false);
            string? commitUrl = remote == null ? null : result.GetCommitRemotePath(remote.Repository);
            string? fileUrl = remote == null ? null : result.GetFileRemotePath(remote.Repository);

            _builder.AppendLine(CultureInfo.InvariantCulture, $"| {Link(result.Hash, commitUrl)} | {result.DateTime:yyyy-MM-dd HH:mm} | {Escape(result.Author)} " +
                $"| {result.ChangeTypeSymbol} | {Link(result.Path, fileUrl)} | {Escape(result.Message)} |");
        }

        _builder.AppendLine();
    }

    private async Task WriteTableAsync(List<CommitMessageSearchResult> results)
    {
        if (results.Count == 0)
            return;

        _builder.AppendLine("| Commit | Date | Author | Message |");
        _builder.AppendLine("| --- | --- | --- | --- |");

        foreach (var result in results)
        {
            var remote = await GetRemoteAsync(result.Query)
                .ConfigureAwait(false);
            string? url = remote == null ? null : result.GetCommitRemotePath(remote.Repository);

            _builder.AppendLine(CultureInfo.InvariantCulture, $"| {Link(result.Hash, url)} | {result.DateTime:yyyy-MM-dd HH:mm} | {Escape(result.Author)} | {Escape(result.Message)} |");
        }

        _builder.AppendLine();
    }

    /// <summary>
    /// Resolved once per repository, resolving it for every result would run git several times per result.
    /// </summary>
    private Task<Remote?> GetRemoteAsync(SearchQuery query)
    {
        if (!_remotes.TryGetValue(query, out var remote))
        {
            remote = ResolveRemoteAsync(query);
            _remotes[query] = remote;
        }

        return remote;
    }

    /// <summary>
    /// Returns null when the remote has no web page (no remote or a local path), its links would not open.
    /// </summary>
    private async Task<Remote?> ResolveRemoteAsync(SearchQuery query)
    {
        Branch branch = await _remoteRepositoryProvider.ResolveRemoteBranchAsync(query)
            .ConfigureAwait(false);
        var repository = await _remoteRepositoryProvider.GetRemoteRepositoryAsync(query.Repository, branch)
            .ConfigureAwait(false);
        return repository != null ? new Remote(branch, repository) : null;
    }

    private static Repository? GetRepository(ISearchResult result) => result switch
    {
        InactiveRepositorySearchResult inactive => inactive.Repository,
        _ => GetQuery(result)?.Repository
    };

    private static SearchQuery? GetQuery(ISearchResult? result) => result switch
    {
        FileContentSearchResult fileContent => fileContent.Query,
        CommitMessageSearchResult commit => commit.Query,
        MissingBranchRepositorySearchResult missingBranch => missingBranch.Query,
        BinaryFileSearchResult binaryFile => binaryFile.Query,
        ErrorSearchResult error => error.Query,
        _ => null
    };

    private static string Link(string text, string? url) => url == null ? Escape(text) : $"[{Escape(text)}]({LinkDestination(url)})";

    /// <summary>
    /// The links are escaped already (the file path, the branch), only the repository address may still have
    /// characters which end a Markdown link destination.
    /// </summary>
    private static string LinkDestination(string url) => url
        .Replace(" ", "%20", StringComparison.Ordinal)
        .Replace("(", "%28", StringComparison.Ordinal)
        .Replace(")", "%29", StringComparison.Ordinal)
        .Replace("<", "%3C", StringComparison.Ordinal)
        .Replace(">", "%3E", StringComparison.Ordinal);

    private static string Escape(string text)
    {
        var escaped = new StringBuilder(text.Length);

        foreach (char c in SingleLine(text))
        {
            if (c is '\\' or '`' or '*' or '_' or '[' or ']' or '<' or '>' or '|')
                escaped.Append('\\');

            escaped.Append(c);
        }

        return escaped.ToString();
    }

    /// <summary>
    /// The pipe has to be escaped even inside a code span, otherwise it ends the table cell.
    /// </summary>
    private static string CodeCell(string text) => CodeSpan(text).Replace("|", "\\|", StringComparison.Ordinal);

    private static string CodeSpan(string text)
    {
        string code = SingleLine(text).Trim();

        if (code.Length == 0)
            return string.Empty;

        if (code.Length > MaxCodeLength)
        {
            // not between the two chars of one character, e.g. an emoji
            int length = char.IsHighSurrogate(code[MaxCodeLength - 1]) ? MaxCodeLength - 1 : MaxCodeLength;
            code = code[..length] + "…";
        }

        int backticks = LongestBacktickRun(code);
        if (backticks == 0)
            return $"`{code}`";

        // as many backticks as the code has in a row would end the span
        string fence = new('`', backticks + 1);
        return $"{fence} {code} {fence}";
    }

    private static int LongestBacktickRun(string text)
    {
        int longest = 0;
        int run = 0;

        foreach (char c in text)
        {
            run = c == '`' ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }

        return longest;
    }

    private static string SingleLine(string text) => text.ReplaceLineEndings(" ");
}
