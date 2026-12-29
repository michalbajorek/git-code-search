using GitCodeSearch.Git;
using GitCodeSearch.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Services.Implementations;

internal class BranchProvider(IGitProcess gitProcess, IRegexProvider regexProvider, Settings settings) : IBranchProvider
{
    private const int MaxParallelBranchQueries = 4;

    public async Task<HashSet<string>> GetAllBranchesAsync(IReadOnlyList<Repository> repositories, CancellationToken cancellationToken = default)
    {
        var branches = new List<string>[repositories.Count];

        await Parallel.ForAsync(0, repositories.Count, new ParallelOptions { MaxDegreeOfParallelism = MaxParallelBranchQueries, CancellationToken = cancellationToken },
            async (i, token) =>
            {
                // a list for each repository, as a set shared by them is not safe to fill in parallel
                branches[i] = [];
                if (!repositories[i].IsActiveRepository())
                    return;

                await foreach (var branch in GetBranchesAsync(repositories[i], token)
                    .ConfigureAwait(false))
                {
                    branches[i].Add(branch);
                }
            })
            .ConfigureAwait(false);

        return [.. branches.SelectMany(names => names)];
    }

    public async Task<HashSet<string>> GetVisibleBranchesAsync(IReadOnlyList<Repository> repositories, CancellationToken cancellationToken = default)
    {
        regexProvider.TryCreate(settings.InvalidBranchRegex, out var invalidBranchNameRegex, out _);

        var branches = await GetAllBranchesAsync(repositories, cancellationToken)
            .ConfigureAwait(false);

        if (invalidBranchNameRegex != null)
        {
            branches.RemoveWhere(revision => invalidBranchNameRegex.IsMatch(new Branch(revision).ShortName));
        }

        return branches;
    }

    /// <summary>
    /// The local and remote branches of one repository, also of an inactive one.
    /// </summary>
    public async IAsyncEnumerable<string> GetBranchesAsync(Repository repository, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        // A symbolic ref such as origin/HEAD points at a branch already in the list.
        string[] arguments = ["for-each-ref", "--format=%(refname)%09%(symref)", "refs/heads", "refs/remotes"];
        await foreach (string line in gitProcess.StreamLinesAsync(repository, arguments, cancellationToken: cancellationToken)
            .ConfigureAwait(false))
        {
            if (line.EndsWith('\t'))
                yield return line[..^1];
        }

        // the lines of a cancelled git just end, the branches read so far are not all of them
        cancellationToken.ThrowIfCancellationRequested();
    }
}
