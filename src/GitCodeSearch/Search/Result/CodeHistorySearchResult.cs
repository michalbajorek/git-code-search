using GitCodeSearch.Model;
using System;

namespace GitCodeSearch.Search.Result;

internal enum FileChangeType
{
    Added,
    Modified,
    Deleted,
    Renamed,
    Other
}

internal record CodeHistorySearchResult(string Message, string Hash, string LongHash, string ParentHash, string Author, DateTime DateTime,
        FileChangeType ChangeType, string Path, string OldPath, CodeHistorySearchQuery HistoryQuery)
    : CommitMessageSearchResult(Message, Hash, LongHash, Author, DateTime, HistoryQuery)
{
    public string ShortPath { get; } = System.IO.Path.GetFileName(Path);

    public string ChangeTypeSymbol => ChangeType switch
    {
        FileChangeType.Added => "+",
        FileChangeType.Deleted => "-",
        FileChangeType.Renamed => "R",
        FileChangeType.Modified => "M",
        _ => "?"
    };

    public string FullPath => System.IO.Path.Combine(Query.Repository.Path, Path);

    /// <summary>
    /// A deleted file no longer exists in the commit itself, so it is shown from the parent commit.
    /// </summary>
    public string GetFileRemotePath(RemoteRepository remote)
    {
        string revision = ChangeType == FileChangeType.Deleted && !string.IsNullOrEmpty(ParentHash) ? ParentHash : LongHash;
        return remote.GetFileUrl(revision, Path);
    }

    public override string ToString() => $"{Hash};{Author};{DateTime:yyyy-MM-dd HH:mm:ss};{ChangeTypeSymbol};{Path};{Message}";
}
