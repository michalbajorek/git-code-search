using System.Text.RegularExpressions;

namespace GitCodeSearch.Services;

/// <summary>
/// Creates regular expressions from patterns typed by the user.
/// </summary>
internal interface IRegexProvider
{
    /// <summary>
    /// Creates the regex of a pattern. Its matching has a time limit, as a pattern of the user may be very slow:
    /// it then throws <see cref="RegexMatchTimeoutException"/>.
    /// </summary>
    /// <param name="regex">Null for an empty pattern, which is valid, and for an invalid one.</param>
    /// <param name="error">Why the pattern is invalid, the message of the parser; null for a valid one.</param>
    /// <returns>False for an invalid pattern.</returns>
    bool TryCreate(string? pattern, out Regex? regex, out string? error);
}
