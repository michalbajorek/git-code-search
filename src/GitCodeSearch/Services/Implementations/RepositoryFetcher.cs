using GitCodeSearch.Git;
using GitCodeSearch.Model;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Services.Implementations;

internal class RepositoryFetcher(IGitProcess gitProcess) : IRepositoryFetcher
{
    /// <summary>
    /// Makes git fail instead of asking, nobody would answer a question of a fetch in the background:
    /// git itself (a user name), the Git Credential Manager (its sign-in window) and OpenSSH (the passphrase of a key,
    /// or an unknown host key, through the askpass window of Git for Windows). A question asked anyway ends with the fetch timeout.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> NonInteractiveEnvironment = new Dictionary<string, string>
    {
        ["GIT_TERMINAL_PROMPT"] = "0",
        ["GCM_INTERACTIVE"] = "never",
        ["SSH_ASKPASS_REQUIRE"] = "never",
    };

    public async Task<string?> FetchAsync(Repository repository, bool interactive = true, CancellationToken cancellationToken = default)
    {
        string[] arguments = interactive
            ? ["fetch", "--all"]
            : ["-c", "credential.interactive=never", "fetch", "--all"];

        try
        {
            var result = await gitProcess.ExecuteAsync(repository, arguments, interactive ? null : NonInteractiveEnvironment, cancellationToken)
                .ConfigureAwait(false);
            if (result.Succeeded)
                return null;

            return string.IsNullOrWhiteSpace(result.Error) ? $"Git fetch exited with code {result.ExitCode}." : result.Error.Trim();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // a repository which cannot be fetched must not stop the fetch of the next ones
            return ex.Message;
        }
    }

    public async Task FetchAllAsync(IReadOnlyList<Repository> repositories, Action<Repository?> onProgress,
        bool interactive = true, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        onProgress(null);

        foreach (var repository in repositories)
        {
            onProgress(repository);

            if (!repository.IsActiveRepository())
                continue;

            using var repositoryCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (timeout != null)
                repositoryCts.CancelAfter(timeout.Value);

            try
            {
                // the next call of onProgress updates the UI (the progress of the fetch)
                repository.FetchError = await FetchAsync(repository, interactive, repositoryCts.Token)
                    .ConfigureAwait(true);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // only the timeout cancels the fetch of one repository
                repository.FetchError = $"The fetch took longer than {FormatTimeout(timeout!.Value)} and was stopped.";
            }

            if (cancellationToken.IsCancellationRequested)
                break;
        }

        onProgress(null);
    }

    private static string FormatTimeout(TimeSpan timeout) =>
        timeout.TotalMinutes >= 1 ? $"{timeout.TotalMinutes:0.#} min" : $"{timeout.TotalSeconds:0.#} s";
}
