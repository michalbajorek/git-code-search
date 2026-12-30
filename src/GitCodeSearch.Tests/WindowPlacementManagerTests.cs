using GitCodeSearch.Model;
using GitCodeSearch.Services.Implementations;
using System;
using System.Threading.Tasks;
using System.Windows;

namespace GitCodeSearch.Tests;

public sealed class WindowPlacementManagerTests
{
    private readonly WindowPlacementManager _manager = new();

    private static void RunWithDialog(Action<Window> test) => DispatcherTest.Run(() =>
    {
        test(new Window
        {
            Width = 1000,
            Height = 640,
            MinWidth = 760,
            MinHeight = 480,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        });
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(false, WindowState.Normal)]
    [InlineData(true, WindowState.Maximized)]
    public void RestoredSizeLeavesThePositionToTheOwner(bool maximized, WindowState state) => RunWithDialog(window =>
    {
        _manager.RestoreSize(window, new WindowPlacement(50, 60, 900, 700, maximized));

        Assert.Equal((900, 700), (window.Width, window.Height));
        Assert.Equal(state, window.WindowState);
        Assert.Equal(WindowStartupLocation.CenterOwner, window.WindowStartupLocation);
        Assert.True(double.IsNaN(window.Left) && double.IsNaN(window.Top));
    });

    [Fact]
    public void RestoredSizeIsNotBelowTheMinimum() => RunWithDialog(window =>
    {
        _manager.RestoreSize(window, new WindowPlacement(0, 0, 100, 100, false));

        Assert.Equal((760, 480), (window.Width, window.Height));
    });

    [Fact]
    public void WithoutASavedSizeTheWindowStaysAsItIs() => RunWithDialog(window =>
    {
        _manager.RestoreSize(window, null);

        Assert.Equal((1000, 640), (window.Width, window.Height));
        Assert.Equal(WindowState.Normal, window.WindowState);
    });

    [Fact]
    public void AWindowNeverShownHasNothingToSave() => RunWithDialog(window => Assert.Null(_manager.SavePlacement(window)));
}
