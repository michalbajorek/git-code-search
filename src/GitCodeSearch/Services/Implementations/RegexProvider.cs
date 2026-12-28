using GitCodeSearch.Utilities;
using Microsoft.Extensions.Logging;
using System;
using System.Text.RegularExpressions;

namespace GitCodeSearch.Services.Implementations;

internal class RegexProvider(ILogger<RegexProvider> logger) : IRegexProvider
{
    public bool TryCreate(string? pattern, out Regex? regex, out string? error)
    {
        regex = null;
        error = null;

        if (string.IsNullOrEmpty(pattern))
            return true;

        try
        {
            regex = new Regex(pattern, RegexOptions.None, TimeSpan.FromMilliseconds(100));
            return true;
        }
        catch (ArgumentException ex)
        {
            logger.InvalidRegexPattern(ex,pattern);
            error = ex.Message;
            return false;
        }
    }
}
