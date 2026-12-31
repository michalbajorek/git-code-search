using GitCodeSearch.Search.Result;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Services;

/// <summary>
/// Reads the files of the search results for the preview.
/// </summary>
internal interface IFileContentProvider
{
    /// <summary>
    /// The file in the searched branch or in the working tree; the one of HEAD when it is gone from the working tree.
    /// </summary>
    Task<string> GetContentAsync(FileContentSearchResult searchResult, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the file before the commit (from the first parent) and after it; a missing side is returned as empty text.
    /// </summary>
    Task<(string Original, string Modified)> GetChangeAsync(CodeHistorySearchResult searchResult, CancellationToken cancellationToken = default);
}
