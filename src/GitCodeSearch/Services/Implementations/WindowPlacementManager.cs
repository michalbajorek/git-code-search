using GitCodeSearch.Model;
using System;
using System.Windows;

namespace GitCodeSearch.Services.Implementations;

internal class WindowPlacementManager : IWindowPlacementManager
{
    public void RestorePlacement(Window window, WindowPlacement? windowPlacement)
    {
        if (windowPlacement is not { } placement || placement.Width < 300 || placement.Height < 200)
        {
            return;
        }

        if (IsPlacedInVisibleArea(placement))
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = placement.Left;
            window.Top = placement.Top;
            window.Width = placement.Width;
            window.Height = placement.Height;

            if (placement.IsMaximized)
            {
                window.WindowState = WindowState.Maximized;
            }
        }

    }

    public void RestoreSize(Window window, WindowPlacement? windowPlacement)
    {
        if (windowPlacement is not { } placement)
        {
            return;
        }

        window.Width = Math.Max(placement.Width, window.MinWidth);
        window.Height = Math.Max(placement.Height, window.MinHeight);

        if (placement.IsMaximized)
        {
            window.WindowState = WindowState.Maximized;
        }
    }

    private static bool IsPlacedInVisibleArea(WindowPlacement placement)
    {
        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                    SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        var bounds = new Rect(placement.Left, placement.Top, placement.Width, placement.Height);
        if (!screen.IntersectsWith(bounds) || Rect.Intersect(screen, bounds).Width < 100)
        {
            return false;
        }

        return true;
    }

    public WindowPlacement? SavePlacement(Window window)
    {
        // started in the background and never shown: the window has no size yet, the saved placement stays as it is
        if (!window.IsLoaded)
        {
            return null;
        }

        var bounds = window.WindowState == WindowState.Normal
            ? new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight)
            : window.RestoreBounds;

        if (bounds.IsEmpty)
        {
            return null;
        }

        return new WindowPlacement(bounds.Left, bounds.Top, bounds.Width, bounds.Height, window.WindowState == WindowState.Maximized);
    }
}
