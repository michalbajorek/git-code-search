using System.ComponentModel;
using System.IO;
using System.Text.Json.Serialization;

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
}
