using GitCodeSearch.Search.Result;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Services;

internal interface IBlameProvider
{
    /// <summary>
    /// Who changed the line of the result last: in the searched branch, or in the working tree, where a changed line is not committed yet.
    /// Null when git cannot tell, e.g. for a file which is not tracked.
    /// </summary>
    Task<LineBlame?> GetBlameAsync(FileContentSearchResult searchResult, CancellationToken cancellationToken = default);
}
