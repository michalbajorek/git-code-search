using System.Collections.Generic;

namespace GitCodeSearch.Model;

/// <summary>
/// A predefined set of file colors; picking it in the settings fills the file color rules, which stay editable.
/// </summary>
internal record FileColorScheme(string Name, string Description, IReadOnlyList<FileColor> Colors, string OtherFilesColor);
