using System.Text.RegularExpressions;

namespace GitCodeSearch.Services;

internal interface IRegexProvider
{
    bool TryCreate(string? pattern, out Regex? regex, out string? error);
}
