using GitCodeSearch.Model;

namespace GitCodeSearch.Search.Result;

/// <param name="TrimmedLength">Number of leading white space characters removed from <paramref name="Text"/>, <paramref name="Column"/> counts them.</param>
internal record FileContentSearchResult(string Text, string Path, int Line, int Column, int Length, FileContentSearchQuery Query, int TrimmedLength = 0) : ISearchResult
{
    private int MatchStart => System.Math.Clamp(Column - 1 - TrimmedLength, 0, Text.Length);
    private int MatchEnd => System.Math.Clamp(MatchStart + Length, MatchStart, Text.Length);

    /// <summary>
    /// The line split around the match, so the list can highlight it.
    /// </summary>
    public string TextBeforeMatch => Text[..MatchStart];
    public string MatchText => Text[MatchStart..MatchEnd];
    public string TextAfterMatch => Text[MatchEnd..];

    public string Expression => Query.Expression;
    public string ShortPath { get; } = System.IO.Path.GetFileName(Path);
    public string FullPath => System.IO.Path.Combine(Query.Repository.Path, Path);

    /// <summary>
    /// The page of the file at the line of the result in the remote branch.
    /// </summary>
    public string GetFileRemotePath(RemoteRepository remote, Branch remoteBranch) => remote.GetFileUrl(remoteBranch.Name, Path, Line);

    internal string Location => $"\"{FullPath}\":{Line}:{Column}";

    public override string ToString() => $"\"{FullPath}\":{Line}:{Column} {Text}";
}

