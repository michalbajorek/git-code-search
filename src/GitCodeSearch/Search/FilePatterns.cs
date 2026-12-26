using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace GitCodeSearch.Search;

/// <summary>
/// The patterns of the file filter. They are compared by value and cannot change,
/// because the search queries are records and include them in their own equality and hash code.
/// </summary>
internal sealed class FilePatterns : IEnumerable<string>, IEquatable<FilePatterns>
{
    private readonly string[] _patterns;

    /// <summary>
    /// Splits the file filter, e.g. "*.cs; *.xaml", into git pathspecs.
    /// The spaces around a pattern are left out (git would look for a file name starting with a space),
    /// and so are the empty ones (git rejects an empty pathspec); no pattern means all files.
    /// </summary>
    internal FilePatterns(string? pattern) => _patterns = Split(pattern);

    private static string[] Split(string? pattern) =>
        (pattern ?? string.Empty).Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    public override string ToString() => string.Join(";", _patterns);

    public bool Equals(FilePatterns? other) => other is not null && _patterns.SequenceEqual(other._patterns);

    public override bool Equals(object? obj) => Equals(obj as FilePatterns);

    public override int GetHashCode()
    {
        HashCode hash = new();
        foreach (string pattern in _patterns)
        {
            hash.Add(pattern);
        }

        return hash.ToHashCode();
    }

    public IEnumerator<string> GetEnumerator() => (_patterns as IEnumerable<string>).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
