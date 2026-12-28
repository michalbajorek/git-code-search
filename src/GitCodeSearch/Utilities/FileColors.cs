using GitCodeSearch.Model;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Media;

namespace GitCodeSearch.Utilities;

/// <summary>
/// Brushes for the file names in the search results, from the file colors of the settings.
/// </summary>
internal static class FileColors
{
    /// <summary>
    /// Contrast a file name keeps to the background of the results, the WCAG minimum for normal text:
    /// a color picked in one theme, e.g. a dark blue, would be hard to read on the background of the other.
    /// </summary>
    public const double MinContrast = 4.5;

    private static Dictionary<string, Color>? _colors;
    private static Color _otherFilesColor = Colors.Gray;

    // the brushes of the colors made readable on the background they were made for
    private static Dictionary<string, SolidColorBrush>? _brushes;
    private static Brush _otherFiles = Brushes.Gray;
    private static Color? _brushesBackground;

    /// <summary>
    /// The brush for the extension of the path; the first rule naming an extension wins.
    /// </summary>
    public static Brush GetBrush(string? path)
    {
        if (_colors == null)
            Update(FileColorSchemes.Default.Colors, FileColorSchemes.Default.OtherFilesColor);

        var background = GetBackground();
        if (_brushes == null || background != _brushesBackground)
            CreateBrushes(background);

        string extension = Path.GetExtension(path ?? string.Empty);
        return _brushes!.TryGetValue(extension, out var brush) ? brush : _otherFiles;
    }

    public static void Update(IEnumerable<FileColor> colors, string otherFilesColor)
    {
        var parsed = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase);

        foreach (var fileColor in colors)
        {
            if (!TryParseColor(fileColor.Color, out var color))
                continue;

            foreach (var extension in ParseExtensions(fileColor.Extensions))
                parsed.TryAdd(extension, color);
        }

        _otherFilesColor = TryParseColor(otherFilesColor, out var other) ? other : Colors.Gray;
        _colors = parsed;
        _brushes = null;
    }

    private static void CreateBrushes(Color? background)
    {
        _brushes = _colors!.ToDictionary(c => c.Key, c => CreateBrush(Readable(c.Value, background)), StringComparer.OrdinalIgnoreCase);
        _otherFiles = CreateBrush(Readable(_otherFilesColor, background));
        _brushesBackground = background;
    }

    /// <summary>
    /// The background of the search results in the theme shown; null without an application, e.g. in the tests.
    /// </summary>
    private static Color? GetBackground() =>
        (System.Windows.Application.Current?.TryFindResource("CardBrush") as SolidColorBrush)?.Color;

    /// <summary>
    /// The color shown for a file color: lighter on a dark background, darker on a light one,
    /// just enough to reach <see cref="MinContrast"/>; a color which already reaches it is kept.
    /// </summary>
    public static Color Readable(Color color, Color? background)
    {
        if (background is not { } back || AccentPalette.ContrastRatio(color, back) >= MinContrast)
            return color;

        var towards = AccentPalette.ContrastRatio(Colors.White, back) > AccentPalette.ContrastRatio(Colors.Black, back)
            ? Colors.White
            : Colors.Black;

        for (int step = 1; step <= 20; step++)
        {
            var mixed = AccentPalette.Mix(color, towards, step / 20.0);
            if (AccentPalette.ContrastRatio(mixed, back) >= MinContrast)
            {
                mixed.A = color.A;
                return mixed;
            }
        }

        return towards;
    }

    /// <summary>
    /// <see cref="Readable(Color, Color?)"/> on the background of the theme shown, e.g. for the samples in the settings.
    /// </summary>
    public static Color Readable(Color color) => Readable(color, GetBackground());

    /// <summary>
    /// "cs; *.csproj, .xml" gives ".cs", ".csproj" and ".xml".
    /// </summary>
    [SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase",
        Justification = "Shown to the user (the sample file name), where extensions are lowercase; compared ignoring the case.")]
    public static IEnumerable<string> ParseExtensions(string? extensions) =>
        (extensions ?? string.Empty)
            .Split([';', ',', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Select(e => e.TrimStart('*').TrimStart('.'))
            .Where(e => e.Length > 0)
            .Select(e => "." + e.ToLowerInvariant())
            .Distinct();

    /// <summary>
    /// Accepts "#RRGGBB" and "#AARRGGBB", the "#" may be left out.
    /// </summary>
    public static bool TryParseColor(string? text, out Color color)
    {
        color = default;
        string hex = (text ?? string.Empty).Trim().TrimStart('#');

        if ((hex.Length != 6 && hex.Length != 8) || !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint value))
            return false;

        byte a = hex.Length == 8 ? (byte)(value >> 24) : (byte)255;
        color = Color.FromArgb(a, (byte)(value >> 16), (byte)(value >> 8), (byte)value);
        return true;
    }

    private static SolidColorBrush CreateBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
