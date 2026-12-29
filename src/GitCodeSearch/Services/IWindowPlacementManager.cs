using GitCodeSearch.Model;
using System.Windows;

namespace GitCodeSearch.Services;

internal interface IWindowPlacementManager
{
    void RestorePlacement(Window window, WindowPlacement windowPlacement);
    WindowPlacement? SavePlacement(Window window);
}
