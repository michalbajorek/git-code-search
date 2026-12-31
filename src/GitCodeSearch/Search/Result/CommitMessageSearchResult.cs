using GitCodeSearch.Model;
using System;

namespace GitCodeSearch.Search.Result;

internal record CommitMessageSearchResult(string Message, string Hash, string LongHash, string Author, DateTime DateTime,
        CommitMessageSearchQuery Query) : ISearchResult
{
    public string GetCommitRemotePath(RemoteRepository remote) => remote.GetCommitUrl(Hash);

    override public string ToString() => $"{Hash};{Author};{DateTime:yyyy-MM-dd HH:mm:ss};{Message}";
}
