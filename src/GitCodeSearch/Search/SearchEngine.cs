using GitCodeSearch.Git;
using GitCodeSearch.Model;
using GitCodeSearch.Search.Provider;
using GitCodeSearch.Search.Result;
using GitCodeSearch.Utilities;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Search
{
    /// <param name="Repositories">The repositories to search, the inactive ones too.</param>
    internal class SearchEngine(string Search, string Author, SearchOptions Options, IReadOnlyList<Repository> Repositories,
        ObservableCollection<ISearchResult> Results, Action<Repository?> OnRepositorySearch, IGitProcess gitProcess)
    {
        /// <summary>
        /// A search may find tens of thousands of results, so the UI thread is given back after this much work of adding them.
        /// </summary>
        private static readonly TimeSpan _timeSlice = TimeSpan.FromMilliseconds(25);

        /// <summary>
        /// How many repositories are searched at once. More hardly gain anything: git grep itself uses all processors.
        /// </summary>
        private const int MaxParallelSearches = 4;

        /// <summary>
        /// The results come in the order of the repositories, the active ones first, also when a later one is searched faster.
        /// </summary>
        public async Task SearchAsync(CancellationToken cancellationToken)
        {
            // all repositories in one pass, so the time slices go on from one to the next: the results of many may be ready at once
            await Repositories
                .OrderByDescending(r => r.IsActiveRepository())
                .ToList()
                .Select(repository => SearchWithProgressAsync(repository, cancellationToken))
                .ConcatAsync(MaxParallelSearches, cancellationToken)
                .ForEachInTimeSlicesAsync(item =>
                {
                    if (item.Started != null)
                        OnRepositorySearch.Invoke(item.Started);
                    if (item.Result != null)
                        Results.Add(item.Result);
                }, _timeSlice, cancellationToken)
                .ConfigureAwait(true);

            OnRepositorySearch.Invoke(null);
        }

        /// <summary>
        /// The repository first, for the progress, which counts the ones not searched too; then its results.
        /// </summary>
        private async IAsyncEnumerable<(Repository? Started, ISearchResult? Result)> SearchWithProgressAsync(Repository repository,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            yield return (repository, null);

            // git cannot start in a folder which is gone, the search of the other repositories goes on
            if (!Repository.IsGitRepository(repository.Path))
            {
                if (repository.Active)
                    yield return (null, new ErrorSearchResult(CreateSearchQuery<SearchQuery>(repository), $"{repository.Path} is missing or is not a git repository."));
            }
            else if (repository.Active)
            {
                await foreach (var result in SearchRepositoryInternalAsync(CreateSearchProvider(repository), cancellationToken)
                    .ConfigureAwait(false))
                    yield return (null, result);
            }
            else if (Options.ShowInactiveRepositories)
            {
                var (count, errorResult) = await CountRepositoryResultsAsync(CreateSearchProvider(repository), cancellationToken)
                    .ConfigureAwait(false);

                if (errorResult != null)
                    yield return (null, errorResult);
                else if (count > 0)
                    yield return (null, new InactiveRepositorySearchResult(repository, count));
            }
        }

        public async Task SearchRepositoryAsync(Repository repository, int index, CancellationToken cancellationToken)
        {
            bool first = true;
            ISearchProvider searchProvider = CreateSearchProvider(repository);
            await SearchRepositoryInternalAsync(searchProvider, cancellationToken).ForEachInTimeSlicesAsync(result =>
            {
                if (first)
                {
                    first = false;
                    Results[index] = result;
                }
                else
                {
                    Results.Insert(index, result);
                }

                index++;
            }, _timeSlice, cancellationToken)
                .ConfigureAwait(true);

            // The last match may have disappeared since git counted the inactive repository.
            cancellationToken.ThrowIfCancellationRequested();
            if (first)
                Results.RemoveAt(index);
        }

        private async IAsyncEnumerable<ISearchResult> SearchRepositoryInternalAsync(ISearchProvider provider, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            string? error = null;

            // as bytes: the lines of git grep are in the encoding of each file
            await foreach (var line in gitProcess.StreamByteLinesAsync(provider.Repository, provider.GetArguments(), e => error = e, cancellationToken)
                .ConfigureAwait(false))
            {
                if (provider.TryParseSearchResult(line, out var searchResult))
                    yield return searchResult;
                else if (TryParseErrorResult(provider, System.Text.Encoding.UTF8.GetString(line), out var errorResult))
                    yield return errorResult;
            }

            if (error != null && TryParseErrorResult(provider, error, out var gitErrorResult))
                yield return gitErrorResult;
        }

        private async Task<(int Count, ISearchResult? ErrorResult)> CountRepositoryResultsAsync(ISearchProvider provider, CancellationToken cancellationToken)
        {
            var result = await gitProcess.ExecuteAsync(provider.Repository, provider.GetCountArguments(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            int count = 0;
            foreach (var line in result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                if (provider.TryParseCount(line.TrimEnd('\r'), out int lineCount))
                    count += lineCount;
            }

            return !result.Succeeded && TryParseErrorResult(provider, result.Error, out var errorResult)
                ? (count, errorResult) : (count, null);
        }

        /// <summary>
        /// False also for a missing branch when the options do not want it reported.
        /// </summary>
        private bool TryParseErrorResult(ISearchProvider provider, string error, [NotNullWhen(true)] out ISearchResult? errorResult) =>
            provider.TryParseErrorResult(error, out errorResult)
            && (Options.WarnOnMissingBranch || errorResult is not MissingBranchRepositorySearchResult);

        private ISearchProvider CreateSearchProvider(Repository repository)
        {
            return Options.SearchType switch
            {
                SearchType.FileContent => new FileContentSearchProvider(CreateSearchQuery<FileContentSearchQuery>(repository)),
                SearchType.CommitMessage => new CommitMessageSearchProvider(CreateSearchQuery<CommitMessageSearchQuery>(repository)),
                SearchType.CodeHistory => new CodeHistorySearchProvider(CreateSearchQuery<CodeHistorySearchQuery>(repository)),
                _ => throw new InvalidOperationException("Invalid search type"),
            };
        }

        private T CreateSearchQuery<T>(Repository repository) where T : SearchQuery
        {
            return Options.SearchType switch
            {
                SearchType.FileContent => (T)(SearchQuery)new FileContentSearchQuery(Search, Options.Pattern, Options.Branch, repository, Options.IsCaseSensitive, Options.IsRegex, Options.IsWholeWord) { Git = gitProcess },
                SearchType.CommitMessage => (T)(SearchQuery)new CommitMessageSearchQuery(Search, Author, Options.Branch, repository, Options.IsCaseSensitive, Options.IsRegex) { Git = gitProcess },
                SearchType.CodeHistory => (T)(SearchQuery)new CodeHistorySearchQuery(Search, Author, Options.Pattern, Options.Branch, repository, Options.IsCaseSensitive, Options.IsRegex) { Git = gitProcess },
                _ => throw new InvalidOperationException("Invalid search type"),
            };
        }
    }
}
