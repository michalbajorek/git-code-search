using GitCodeSearch.Model;
using GitCodeSearch.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Services.Implementations;

internal class BranchProvider(IRegexProvider regexProvider) : IBranchProvider
{
    private const int MaxParallelBranchQueries = 4;

    /// <summary>
    /// Branches of the active repositories, including the ones the invalid branch regex leaves out.
    /// </summary>
    public async Task<HashSet<string>> GetAllBranchesAsync(IReadOnlyList<Repository> repositories, CancellationToken cancellationToken = default)
    {
        // the settings may replace the list while the branches are read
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

    /// <summary>
    /// Branches of the active repositories without the ones the invalid branch regex leaves out.
    /// </summary>
    public async Task<HashSet<string>> GetVisibleBranchesAsync(IReadOnlyList<Repository> repositories, CancellationToken cancellationToken = default)
    {
        regexProvider.TryCreate(Settings.Current.InvalidBranchRegex, out var invalidBranchNameRegex, out _);

        var branches = await GetAllBranchesAsync(repositories, cancellationToken)
            .ConfigureAwait(false);

        if (invalidBranchNameRegex != null)
        {
            branches.RemoveWhere(invalidBranchNameRegex.IsMatch);
        }

        return branches;
    }

    /// <summary>
    /// The remote branches of one repository, also of an inactive one.
    /// </summary>
    internal static async IAsyncEnumerable<string> GetBranchesAsync(Repository repository, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (string line in GitProcess.RunLinesAsync(repository, ["branch", "-r"], cancellationToken: cancellationToken)
            .ConfigureAwait(false))
        {
            if (line.Contains(" -> ", StringComparison.Ordinal))
            {
                continue;
            }

            yield return line.Trim();
        }

        // the lines of a cancelled git just end, the branches read so far are not all of them
        cancellationToken.ThrowIfCancellationRequested();
    }
}
