using GitCodeSearch.Git;
using GitCodeSearch.Model;
using GitCodeSearch.Search.Result;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Services.Implementations;

internal sealed class BlameProvider(IGitProcess gitProcess) : IBlameProvider
{
    public async Task<LineBlame?> GetBlameAsync(FileContentSearchResult searchResult, CancellationToken cancellationToken = default)
    {
        var (repository, branch) = searchResult.Query;

        // the same version as the preview: the working tree, or HEAD for a file which is gone from it, see IFileContentProvider
        // blame reads "--end-of-options" as the revision, so a revision which looks like an option is not passed at all
        string revision = branch != Branch.Empty ? branch.Revision
            : File.Exists(searchResult.FullPath) ? string.Empty
            : "HEAD";
        if (revision.StartsWith('-'))
            return null;

        string output = await gitProcess.GetOutputAsync(repository, BlameArguments(revision, searchResult.Path, searchResult.Line), cancellationToken)
            .ConfigureAwait(false);
        return LineBlame.Parse(output);
    }

    internal static string[] BlameArguments(string revision, string path, int line) =>
        string.IsNullOrEmpty(revision)
            ? ["blame", "--porcelain", "-L", $"{line},{line}", "--", path]
            : ["blame", "--porcelain", "-L", $"{line},{line}", revision, "--", path];
}
