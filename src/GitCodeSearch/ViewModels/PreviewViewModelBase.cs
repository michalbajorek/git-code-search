namespace GitCodeSearch.ViewModels;

/// <summary>
/// What the preview pane shows, with the texts of its header.
/// </summary>
internal abstract class PreviewViewModelBase : ViewModelBase
{
    /// <summary>
    /// First in the header, so a long path trims its directory rather than the name of the file.
    /// </summary>
    public abstract string FileName { get; }

    /// <summary>
    /// Where the previewed file is, after its name; the commit of a change comes first, its directory last.
    /// </summary>
    public abstract string Details { get; }

    /// <summary>
    /// The tool tip of the header, with the whole path.
    /// </summary>
    public abstract string Title { get; }
}
