using GitCodeSearch.Model;
using GitCodeSearch.Search.Provider;
using GitCodeSearch.Utilities;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace GitCodeSearch.Tests;

/// <summary>
/// Runs the searches in a branch with the real git: the branch is a revision, never an option.
/// </summary>
public sealed class BranchArgumentTests : IDisposable
{
    private static readonly TimeSpan _timeout = TestData.GitTimeout;

    private readonly TemporaryGitRepository _temporary = new();

    public BranchArgumentTests() => _temporary.Commit("a.txt", "foo\n");

    public void Dispose() => _temporary.Dispose();

    private string OutputFile => Path.Combine(_temporary.Path, "written.txt");

    private IEnumerable<ISearchProvider> CreateProviders(Branch branch)
    {
        var repository = _temporary.Repository;
        yield return new FileContentSearchProvider(TestData.FileContentQuery(branch: branch, repository: repository));
        yield return new CommitMessageSearchProvider(TestData.CommitMessageQuery("Add", branch: branch, repository: repository));
        yield return new CodeHistorySearchProvider(TestData.CodeHistoryQuery(branch: branch, repository: repository));
    }

    [Fact]
    public async Task SearchesFindResultsInABranch()
    {
        foreach (var provider in CreateProviders(new Branch("HEAD")))
        {
            var (output, error) = await GitProcess.RunWithErrorAsync(_temporary.Repository, provider.GetArguments()).WaitAsync(_timeout);
            var (count, countError) = await GitProcess.RunWithErrorAsync(_temporary.Repository, provider.GetCountArguments()).WaitAsync(_timeout);

            Assert.Empty(error);
            Assert.Empty(countError);
            Assert.NotEmpty(output.Trim());
            Assert.NotEmpty(count.Trim());
        }
    }

    [Fact]
    public async Task BranchLookingLikeAnOptionIsNotAnOption()
    {
        // e.g. a favourite branch typed by the user
        foreach (var provider in CreateProviders(new Branch($"--output={OutputFile}")))
        {
            var (_, error) = await GitProcess.RunWithErrorAsync(_temporary.Repository, provider.GetArguments()).WaitAsync(_timeout);
            await GitProcess.RunWithErrorAsync(_temporary.Repository, provider.GetCountArguments()).WaitAsync(_timeout);

            Assert.NotEmpty(error);
            Assert.False(File.Exists(OutputFile), $"{provider.GetType().Name} wrote {OutputFile}");
        }
    }
}
