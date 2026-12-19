using GitCodeSearch.Model;
using GitCodeSearch.Search.Result;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace GitCodeSearch.Search.Provider;

internal abstract class AbstractSearchProvider(SearchQuery query) : ISearchProvider
{
    public abstract Repository Repository { get; }
    public abstract IEnumerable<string> GetArguments();

    /// <summary>
    /// As UTF-8, the encoding of what git itself writes, e.g. commit messages; see <see cref="TryParseSearchResult(string, out ISearchResult?)"/>.
    /// </summary>
    public virtual bool TryParseSearchResult(byte[] line, [NotNullWhen(true)] out ISearchResult? searchResult) =>
        TryParseSearchResult(System.Text.Encoding.UTF8.GetString(line), out searchResult);

    /// <summary>
    /// Parses a line of output decoded as UTF-8; a provider which parses the bytes itself has none.
    /// </summary>
    protected virtual bool TryParseSearchResult(string text, [NotNullWhen(true)] out ISearchResult? searchResult)
    {
        searchResult = null;
        return false;
    }

    /// <summary>
    /// The arguments of a revision to search: "--end-of-options" first, so a branch typed by the user
    /// (a favourite branch), e.g. "--output=...", never becomes an option of git.
    /// </summary>
    protected static IEnumerable<string> RevisionArguments(string revision) => ["--end-of-options", revision];

    /// <summary>
    /// <see cref="RevisionArguments"/> of the branch of the query; none for the working tree, git's default.
    /// </summary>
    protected IEnumerable<string> BranchArguments => query.Branch == Branch.Empty ? [] : RevisionArguments(query.Branch);

    public abstract IEnumerable<string> GetCountArguments();
    public abstract bool TryParseCount(string text, out int count);

    /// <summary>
    /// The error of a git grep older than 2.44, which takes "--end-of-options" for the revision; not a missing branch.
    /// </summary>
    private const string OutdatedGitError = "fatal: unable to resolve revision: --end-of-options";

    internal const string OutdatedGitMessage = "Git 2.44 or newer is needed to search the content of a branch. Update Git, or search the working tree.";

    public virtual bool TryParseErrorResult(string error, [NotNullWhen(true)] out ISearchResult? errorResult)
    {
        if (error.StartsWith(OutdatedGitError, StringComparison.Ordinal))
        {
            errorResult = new ErrorSearchResult(query, OutdatedGitMessage);
            return true;
        }

        if (error.StartsWith("fatal: unable to resolve revision", StringComparison.Ordinal) || error.StartsWith("fatal: ambiguous argument", StringComparison.Ordinal) || error.StartsWith("fatal: bad revision", StringComparison.Ordinal))
        {
            errorResult = new MissingBranchRepositorySearchResult(query);
            return Settings.Current.WarnOnMissingBranch;
        }
        else if(string.IsNullOrEmpty(error))
        {
            errorResult = null;
            return false;
        }
        else
        {
            errorResult = new ErrorSearchResult(query, error.Trim());
            return true;
        }

    }
}
