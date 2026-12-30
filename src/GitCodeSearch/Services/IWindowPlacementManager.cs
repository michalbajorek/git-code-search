using GitCodeSearch.Model;
using System.Windows;

namespace GitCodeSearch.Services;

/// <summary>
/// Keeps the position and the size of a window between two runs of the application.
/// </summary>
internal interface IWindowPlacementManager
{
    /// <summary>
    /// The saved bounds are used only when they are still on a screen, a monitor may have been disconnected.
    /// </summary>
    /// <param name="windowPlacement">Null when nothing was saved yet: the window stays as it is.</param>
    void RestorePlacement(Window window, WindowPlacement? windowPlacement);

    /// <summary>
    /// For a dialog, which is placed over its owner and not where it was closed: restores the size and the maximized state only.
    /// </summary>
    /// <param name="windowPlacement">Null when nothing was saved yet: the window stays as it is.</param>
    void RestoreSize(Window window, WindowPlacement? windowPlacement);

    /// <returns>Null when the window has no bounds to save, the ones saved before should then be kept.</returns>
    WindowPlacement? SavePlacement(Window window);
}
