using GitCodeSearch.Converters;
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace GitCodeSearch.Model;

[JsonConverter(typeof(BranchConverter))]
internal sealed class Branch : IEquatable<Branch>
{
    private const string Heads = "refs/heads/";
    private const string Remotes = "refs/remotes/";
    private const string LocalSuffix = " (local)";

    public static readonly Branch Empty = new(string.Empty);

    public Branch(string revision)
    {
        Revision = revision;
        IsLocal = revision.StartsWith(Heads, StringComparison.Ordinal);
        ShortName = IsLocal ? revision[Heads.Length..]
            : revision.StartsWith(Remotes, StringComparison.Ordinal) ? revision[Remotes.Length..] : revision;

        // A slash in a local name belongs to the branch, e.g. feature/topic.
        int separator = IsLocal ? -1 : ShortName.IndexOf('/', StringComparison.Ordinal);
        Remote = separator > 0 ? ShortName[..separator] : string.Empty;
        Name = separator > 0 ? ShortName[(separator + 1)..] : ShortName;
    }

    public bool IsFavourite { get; set; }
    public string Revision { get; }
    public string ShortName { get; }
    public string Name { get; }
    public string Remote { get; }
    private bool IsLocal { get; }

    public override string ToString() => Revision.Length == 0 ? "Working tree" : IsLocal ? ShortName + LocalSuffix : ShortName;

    public static implicit operator string(Branch branch) => branch.ToString();

    public static Branch FromDisplayName(string name) =>
        new(name.EndsWith(LocalSuffix, StringComparison.Ordinal) ? Heads + name[..^LocalSuffix.Length] : name);

    // Older settings and manually entered favourites can contain an unqualified name.
    public Branch Resolve(IReadOnlySet<string> revisions)
    {
        if (Revision.Length == 0 || Revision.StartsWith("refs/", StringComparison.Ordinal))
            return this;
        if (revisions.Contains(Remotes + Revision))
            return new Branch(Remotes + Revision);
        return revisions.Contains(Heads + Revision) ? new Branch(Heads + Revision) : this;
    }

    // Refreshing the list rebuilds the objects, but the same revision still identifies the same search.
    public bool Equals(Branch? other) => other != null && Revision == other.Revision;
    public override bool Equals(object? obj) => Equals(obj as Branch);
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Revision);
}
