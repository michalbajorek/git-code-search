using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace GitCodeSearch.Search.Index;

/// <summary>
/// The trigrams a file must have to match a search: those of the text which every match contains. A file without
/// one of them cannot match, so only the files with all of them are searched. When no such trigram is known,
/// e.g. for "ab" or ".*", the index cannot help and git grep searches all files.
/// It may leave out trigrams a match must have, which only makes more files searched, but it never takes one
/// a match may lack: then a file which matches would not be searched.
/// </summary>
internal static class TrigramQuery
{
    /// <returns>The keys of the trigrams (<see cref="Trigrams.Key"/>), null when the index cannot narrow the search.</returns>
    public static IReadOnlyList<int>? GetRequiredTrigrams(string expression, bool isRegex, bool isCaseSensitive)
    {
        // git grep takes each line of a pattern as a pattern of its own: a match need not contain the others
        if (string.IsNullOrEmpty(expression) || expression.Contains('\n', StringComparison.Ordinal) || expression.Contains('\r', StringComparison.Ordinal))
            return null;

        var literals = isRegex ? GetRegexLiterals(expression) : [expression];

        if (literals == null)
            return null;

        // ignoring case, git matches other bytes for a letter which is not ASCII ("Ą" for "ą"); with such a letter
        // in the pattern it matches by Unicode, where even an ASCII letter has another form: "K" (Kelvin) for "k", "ſ" for "s"
        bool hasNonAscii = expression.Any(c => c >= 0x80);
        var keys = new HashSet<int>();

        foreach (string literal in literals)
        {
            var bytes = Encoding.UTF8.GetBytes(literal);
            Trigrams.AddKeys(bytes, keys, asciiOnly: !isCaseSensitive);

            if (!isCaseSensitive && hasNonAscii)
                keys.RemoveWhere(HasUnicodeCaseVariant);
        }

        return keys.Count == 0 ? null : [.. keys.Order()];
    }

    private static bool HasUnicodeCaseVariant(int key)
    {
        for (int shift = 0; shift <= 16; shift += 8)
        {
            if (((key >> shift) & 0xFF) is (byte)'k' or (byte)'s')
                return true;
        }

        return false;
    }

    /// <summary>
    /// The texts every match of a Perl regular expression (git grep --perl-regexp) contains: the runs of plain
    /// characters outside of groups. Null when the expression has something this does not understand,
    /// e.g. an alternative at the top ("a|b": a match need contain neither) or options which change how text is read.
    /// </summary>
    internal static List<string>? GetRegexLiterals(string pattern)
    {
        var literals = new List<string>();
        var run = new StringBuilder();
        int depth = 0;
        int i = 0;

        void EndRun()
        {
            if (run.Length > 0)
                literals.Add(run.ToString());

            run.Clear();
        }

        // the character before a quantifier which allows none of it, e.g. "?", is not in every match
        void DropLast()
        {
            if (run.Length == 0)
                return;

            run.Length--;

            if (run.Length > 0 && char.IsHighSurrogate(run[^1]))
                run.Length--;
        }

        void Add(char c)
        {
            if (depth == 0)
                run.Append(c);
        }

        while (i < pattern.Length)
        {
            char c = pattern[i];

            switch (c)
            {
                case '\\':
                    if (i + 1 >= pattern.Length)
                        return null;

                    char escaped = pattern[i + 1];

                    if (char.IsHighSurrogate(escaped))
                    {
                        // an escaped character beyond the BMP: left out, with both of its halves
                        EndRun();
                        i += 3;
                        break;
                    }

                    if (!char.IsAsciiLetterOrDigit(escaped))
                    {
                        Add(escaped);
                    }
                    else if ("dDwWsSbBhHvVRXKAzZGnrtfeaE".Contains(escaped, StringComparison.Ordinal))
                    {
                        // a class of characters, an assertion or a control character: not plain text
                        EndRun();
                    }
                    else
                    {
                        // \x41, \Q...\E, \p{L}, \1, \k<name>...: what follows belongs to it
                        return null;
                    }

                    i += 2;
                    break;

                case '[':
                    EndRun();
                    i = SkipClass(pattern, i);

                    if (i < 0)
                        return null;

                    break;

                case '(':
                    if (i + 1 < pattern.Length && pattern[i + 1] == '*')
                        return null;

                    if (i + 2 < pattern.Length && pattern[i + 1] == '?' && !IsGroupWithoutOptions(pattern[i + 2]))
                        return null;

                    EndRun();
                    depth++;
                    i++;
                    break;

                case ')':
                    if (depth == 0)
                        return null;

                    depth--;
                    i++;
                    break;

                case '|':
                    if (depth == 0)
                        return null;

                    i++;
                    break;

                case '?':
                case '*':
                    if (depth == 0)
                    {
                        DropLast();
                        EndRun();
                    }

                    i++;
                    break;

                case '+':
                    if (depth == 0)
                        EndRun();

                    i++;
                    break;

                case '{':
                    if (depth == 0)
                    {
                        // "{" is a quantifier only as "{2}", "{2,}" or "{2,5}", else plain; both are safe without the character before
                        DropLast();
                        EndRun();
                    }

                    i = SkipQuantifier(pattern, i);
                    break;

                case '.':
                case '^':
                case '$':
                    if (depth == 0)
                        EndRun();

                    i++;
                    break;

                default:
                    Add(c);
                    i++;
                    break;
            }
        }

        if (depth != 0)
            return null;

        EndRun();
        return literals;
    }

    /// <summary>
    /// Whether "(?" followed by <paramref name="next"/> is a group which changes no option of the expression:
    /// "(?:", a lookaround "(?=", "(?!", "(?&lt;=", "(?&lt;!", a named group "(?&lt;name&gt;" or "(?P&lt;name&gt;", an atomic group "(?&gt;"
    /// or a branch reset "(?|". Options such as "(?x)" change how the rest is read, e.g. spaces are left out.
    /// </summary>
    private static bool IsGroupWithoutOptions(char next) => next is ':' or '=' or '!' or '<' or '>' or '|' or 'P';

    /// <returns>The index after the class "[...]" which starts at <paramref name="start"/>, -1 when it does not end.</returns>
    private static int SkipClass(string pattern, int start)
    {
        int i = start + 1;

        if (i < pattern.Length && pattern[i] == '^')
            i++;

        // "]" first is a character of the class
        if (i < pattern.Length && pattern[i] == ']')
            i++;

        while (i < pattern.Length)
        {
            char c = pattern[i];

            if (c == '\\')
            {
                i += 2;
            }
            else if (c == '[' && i + 1 < pattern.Length && pattern[i + 1] == ':')
            {
                // a POSIX class, e.g. "[:alpha:]"
                int end = pattern.IndexOf(":]", i + 2, StringComparison.Ordinal);

                if (end < 0)
                    return -1;

                i = end + 2;
            }
            else if (c == ']')
            {
                return i + 1;
            }
            else
            {
                i++;
            }
        }

        return -1;
    }

    /// <returns>The index after "{2}", "{2,}" or "{2,5}" at <paramref name="start"/>, or after the "{" when it is plain text.</returns>
    private static int SkipQuantifier(string pattern, int start)
    {
        int i = start + 1;
        bool hasDigit = false;

        while (i < pattern.Length && (char.IsAsciiDigit(pattern[i]) || pattern[i] == ',' || pattern[i] == ' '))
        {
            hasDigit |= char.IsAsciiDigit(pattern[i]);
            i++;
        }

        return hasDigit && i < pattern.Length && pattern[i] == '}' ? i + 1 : start + 1;
    }
}
