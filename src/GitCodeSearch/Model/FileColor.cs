namespace GitCodeSearch.Model;

/// <summary>
/// Color of the file names with the given extensions in the search results.
/// </summary>
/// <param name="Extensions">Extensions separated by ';', ',' or spaces, with or without the leading "*." or ".".</param>
/// <param name="Color">Color as "#RRGGBB" or "#AARRGGBB".</param>
internal record FileColor(string Extensions, string Color);
