using GitCodeSearch.Git;
using GitCodeSearch.Utilities;
using System.ComponentModel;
using System.IO;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Model;

internal class Repository(string path, bool active) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public bool Active { get; set; } = active;

    public string Path { get; set; } = path;

    [JsonIgnore]
    public string Name { get; } = System.IO.Path.GetFileName(path);

    [JsonIgnore]
    public RepositoryStatus? Status
    {
        get;
        set
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status)));
        }
    }

    /// <summary>
    /// Why the last fetch of <see cref="Services.IRepositoryFetcher.FetchAllAsync"/> failed, null when it succeeded or there was none.
    /// </summary>
    [JsonIgnore]
    public string? FetchError
    {
        get;
        set
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FetchError)));
        }
    }

    public bool IsActiveRepository()
    {
        if (!Active)
            return false;
        if (string.IsNullOrEmpty(Path))
            return false;
        return IsGitRepository(Path);
    }

    /// <summary>
    /// A repository has a .git directory; a worktree or a submodule has a .git file pointing to its git directory.
    /// </summary>
    public static bool IsGitRepository(string? path)
    {
        if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
            return false;

        string dotGit = System.IO.Path.Combine(path, ".git");
        return Directory.Exists(dotGit) || File.Exists(dotGit);
    }

    public async Task<string> ReadFileAtRevisionAsync(IGitProcess git, string revision, string path, CancellationToken cancellationToken = default)
    {
        // A branch entered by the user must never be treated as an option.
        var bytes = await git.GetOutputBytesAsync(this, ["show", "--end-of-options", $"{revision}:{path}"], cancellationToken)
            .ConfigureAwait(false);
        return TextDecoding.DecodeFile(bytes);
    }

    /// <summary>
    /// Whether a remote branch contains the commit, so the remote repository has a page for it; false for a commit not pushed yet.
    /// </summary>
    /// <param name="hash">The full hash of the commit: it does not look like an option.</param>
    public async Task<bool> IsOnRemoteBranchAsync(IGitProcess git, string hash, CancellationToken token = default)
    {
        await foreach (string _ in git.StreamLinesAsync(this, ["branch", "-r", "--contains", hash], cancellationToken: token)
            .ConfigureAwait(false))
        {
            return true;
        }

        return false;
    }
}
