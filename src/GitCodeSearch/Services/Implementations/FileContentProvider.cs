using GitCodeSearch.Git;
using GitCodeSearch.Model;
using GitCodeSearch.Search.Result;
using GitCodeSearch.Utilities;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Services.Implementations;

internal sealed class FileContentProvider(IGitProcess gitProcess) : IFileContentProvider
{
    public async Task<string> GetContentAsync(FileContentSearchResult searchResult, CancellationToken cancellationToken = default)
    {
        var (repository, branch) = searchResult.Query;

        // decoded like the lines of the results, so the columns of the hits fit; see TextDecoding
        if (branch == Branch.Empty && File.Exists(searchResult.FullPath))
        {
            return TextDecoding.DecodeFile(await File.ReadAllBytesAsync(searchResult.FullPath, cancellationToken)
                .ConfigureAwait(false));
        }

        string revision = branch == Branch.Empty ? "HEAD" : branch.Revision;
        return await ReadFileAtRevisionAsync(repository, revision, searchResult.Path, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<(string Original, string Modified)> GetChangeAsync(CodeHistorySearchResult searchResult, CancellationToken cancellationToken = default)
    {
        var repository = searchResult.Query.Repository;

        var originalTask = searchResult.ChangeType == FileChangeType.Added || string.IsNullOrEmpty(searchResult.ParentHash)
            ? Task.FromResult(string.Empty)
            : ReadFileAtRevisionAsync(repository, searchResult.ParentHash, searchResult.OldPath, cancellationToken);

        var modifiedTask = searchResult.ChangeType == FileChangeType.Deleted
            ? Task.FromResult(string.Empty)
            : ReadFileAtRevisionAsync(repository, searchResult.LongHash, searchResult.Path, cancellationToken);

        return (await originalTask.ConfigureAwait(false), await modifiedTask.ConfigureAwait(false));
    }

    private async Task<string> ReadFileAtRevisionAsync(Repository repository, string revision, string path, CancellationToken cancellationToken)
    {
        // A branch entered by the user must never be treated as an option.
        var bytes = await gitProcess.GetOutputBytesAsync(repository, ["show", "--end-of-options", $"{revision}:{path}"], cancellationToken)
            .ConfigureAwait(false);
        return TextDecoding.DecodeFile(bytes);
    }
}
