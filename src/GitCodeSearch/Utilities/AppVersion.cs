using System;
using System.Reflection;

namespace GitCodeSearch.Utilities;

/// <summary>
/// The version of the running build: that of the tag for a release, "0.0.0-dev" otherwise, with the commit it was built from.
/// </summary>
internal static class AppVersion
{
    private const int ShortHashLength = 7;

    public static string Current { get; } = Format(
        typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <param name="informationalVersion">"version+commit", as the SDK writes it; without the commit when built outside a git repository.</param>
    internal static string Format(string? informationalVersion)
    {
        if (string.IsNullOrEmpty(informationalVersion))
            return "unknown";

        int separator = informationalVersion.IndexOf('+', StringComparison.Ordinal);
        if (separator < 0)
            return informationalVersion;

        string commit = informationalVersion[(separator + 1)..];
        return $"{informationalVersion[..separator]} ({commit[..Math.Min(commit.Length, ShortHashLength)]})";
    }
}
