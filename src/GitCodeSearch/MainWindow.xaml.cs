using GitCodeSearch.Model;
using GitCodeSearch.Services;
using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;
using GitCodeSearch.Views;
using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace GitCodeSearch;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "A window is not disposed; its Closed handler disposes the icon of the notification area.")]
internal partial class MainWindow : Window
{
    private MainViewModel ViewModel
    {
        get;
        set
        {
            field = value;
            DataContext = value;
        }
    }

    private readonly IUserMessages _messages;
    private readonly ISettingsService _settings;

    public MainWindow(MainViewModel viewModel, IUserMessages messages, ISettingsService settings)
    {
        _settings = settings;
        InitializeComponent();
        _messages = messages;
        ViewModel = viewModel;
        Activated += (s, e) => ViewModel.RepositoryStatus.RefreshOnActivation();
        Closing += (s, e) => ViewModel.RepositoryStatus.CancelAutoFetch();
        Loaded += (s, e) => ViewModel.Loaded();

        // after Windows gives the window back its focus, or after the focus has gone from an element of the window
        Activated += (s, e) => Dispatcher.BeginInvoke(RestoreLostFocus, DispatcherPriority.Background);
        IsKeyboardFocusWithinChanged += (s, e) =>
        {
            if (!(bool)e.NewValue)
                Dispatcher.BeginInvoke(RestoreLostFocus, DispatcherPriority.Background);
        };

        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
        UpdatePreviewColumn();

        RestorePlacement();
        Closing += (s, e) => SavePlacement();
        StateChanged += (s, e) => UpdateTitleBarForState();
        UpdateTitleBarForState();
    }

    #region Own title bar

    private void MinimizeWindow_Executed(object sender, ExecutedRoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
    private void MaximizeWindow_Executed(object sender, ExecutedRoutedEventArgs e) => SystemCommands.MaximizeWindow(this);
    private void RestoreWindow_Executed(object sender, ExecutedRoutedEventArgs e) => SystemCommands.RestoreWindow(this);
    private void CloseWindow_Executed(object sender, ExecutedRoutedEventArgs e) => SystemCommands.CloseWindow(this);
    private void HideMenuItem_Click(object sender, RoutedEventArgs e) => Close();

    /// <summary>
    /// A maximized window with a custom chrome reaches past the screen by the width of its resize frame,
    /// which would cut the title bar and the window buttons.
    /// </summary>
    private void UpdateTitleBarForState()
    {
        bool maximized = WindowState == WindowState.Maximized;
        MaximizeButton.Visibility = maximized ? Visibility.Collapsed : Visibility.Visible;
        RestoreButton.Visibility = maximized ? Visibility.Visible : Visibility.Collapsed;

        double frame = 0;
        if (maximized)
        {
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            frame = (NativeMethods.GetSystemMetrics(NativeMethods.SM_CXSIZEFRAME)
                + NativeMethods.GetSystemMetrics(NativeMethods.SM_CXPADDEDBORDER)) / scale;
        }
        RootGrid.Margin = new Thickness(frame);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(handle)?.AddHook(TitleBarHook);

        _globalHotKey = new GlobalHotKeyRegistration(handle);
        HwndSource.FromHwnd(handle)?.AddHook(GlobalHotKeyHook);
        UpdateGlobalHotKey();
        UpdateBackground();
        ViewModel.SettingsApplied += () =>
        {
            UpdateGlobalHotKey();
            UpdateBackground();
        };
        ViewModel.ExitRequested += Exit;
        Closed += (s, e) =>
        {
            _globalHotKey.Unregister();
            _trayIcon?.Dispose();
            _trayIcon = null;
        };

        // Windows 11 rounds the corners of the window frame; Windows 10 has no such attribute and fails, the corners stay square
        int corner = NativeMethods.DWMWCP_ROUND;
        _ = NativeMethods.DwmSetWindowAttribute(handle, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
    }

    /// <summary>
    /// Windows 11 shows the snap layouts when the maximize button answers HTMAXBUTTON to the hit test,
    /// so the button is hit tested here; the mouse then no longer reaches it, so its hover and click are handled here too.
    /// </summary>
    private IntPtr TitleBarHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case NativeMethods.WM_NCHITTEST:
                bool over = IsOverMaximizeButton(lParam);
                SetCaptionButtonHover(over);
                if (over)
                {
                    handled = true;
                    return NativeMethods.HTMAXBUTTON;
                }
                break;
            case NativeMethods.WM_NCLBUTTONDOWN when wParam == NativeMethods.HTMAXBUTTON:
                handled = true;
                break;
            case NativeMethods.WM_NCLBUTTONUP when wParam == NativeMethods.HTMAXBUTTON:
                handled = true;
                if (WindowState == WindowState.Maximized)
                    SystemCommands.RestoreWindow(this);
                else
                    SystemCommands.MaximizeWindow(this);
                break;
            case NativeMethods.WM_NCMOUSELEAVE:
                SetCaptionButtonHover(false);
                break;
        }
        return IntPtr.Zero;
    }

    private Button VisibleMaximizeButton => WindowState == WindowState.Maximized ? RestoreButton : MaximizeButton;

    private bool IsOverMaximizeButton(IntPtr lParam)
    {
        var button = VisibleMaximizeButton;
        if (!button.IsVisible)
            return false;

        // screen coordinates in physical pixels, signed for monitors left of or above the primary one
        int x = unchecked((short)(long)lParam);
        int y = unchecked((short)((long)lParam >> 16));
        try
        {
            var topLeft = button.PointToScreen(new Point(0, 0));
            var bottomRight = button.PointToScreen(new Point(button.ActualWidth, button.ActualHeight));
            return x >= topLeft.X && x < bottomRight.X && y >= topLeft.Y && y < bottomRight.Y;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private void SetCaptionButtonHover(bool hover)
    {
        var button = VisibleMaximizeButton;
        if (hover)
            button.SetResourceReference(BackgroundProperty, "PressedOverlayBrush");
        else
            button.ClearValue(BackgroundProperty);
    }

    #endregion

    /// <summary>
    /// The saved bounds are used only when they are still on a screen, a monitor may have been disconnected.
    /// </summary>
    private void RestorePlacement()
    {
        if (_settings.Current.MainWindow is not { } placement || placement.Width < 300 || placement.Height < 200)
            return;

        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        var bounds = new Rect(placement.Left, placement.Top, placement.Width, placement.Height);
        if (!screen.IntersectsWith(bounds) || Rect.Intersect(screen, bounds).Width < 100)
            return;

        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = placement.Left;
        Top = placement.Top;
        Width = placement.Width;
        Height = placement.Height;
        if (placement.IsMaximized)
            WindowState = WindowState.Maximized;
    }

    private void SavePlacement()
    {
        // started in the background and never shown: the window has no size yet, the saved placement stays as it is
        if (!IsLoaded)
            return;

        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
        if (!bounds.IsEmpty)
            _settings.Current.MainWindow = new WindowPlacement(bounds.Left, bounds.Top, bounds.Width, bounds.Height, WindowState == WindowState.Maximized);

        if (ViewModel.IsPreviewVisible && PreviewColumn.ActualWidth > 0)
            _settings.Current.PreviewWidth = PreviewColumn.ActualWidth;
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.IsPreviewVisible))
            return;

        UpdatePreviewColumn();

        if (ViewModel.IsPreviewVisible)
            FindVisualChild<SearchView>(TabControl)?.RefreshPreview();
    }

    /// <summary>
    /// A hidden pane must not keep its width, the results then take the whole window.
    /// </summary>
    private void UpdatePreviewColumn()
    {
        PreviewColumn.MinWidth = ViewModel.IsPreviewVisible ? 200 : 0;
        PreviewColumn.Width = ViewModel.IsPreviewVisible
            ? new GridLength(Math.Max(200, _settings.Current.PreviewWidth))
            : new GridLength(0);
    }

    private void PreviewSplitter_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        _settings.Current.PreviewWidth = PreviewColumn.ActualWidth;
    }

    /// <summary>
    /// The headers are in one scrolled row, so a new or selected tab may be out of view.
    /// </summary>
    private void TabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // selection changes of the result lists bubble up too
        if (e.OriginalSource != TabControl)
            return;

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (TabControl.ItemContainerGenerator.ContainerFromItem(TabControl.SelectedItem) is TabItem tabItem)
                tabItem.BringIntoView();
        });
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;

        if (e.Key == Key.F && modifiers is (ModifierKeys.Control | ModifierKeys.Shift) or ModifierKeys.Control)
        {
            FocusSearchBox();
            e.Handled = true;
        }
        else if (e.Key == Key.F8 && modifiers is ModifierKeys.None or ModifierKeys.Shift)
        {
            FindVisualChild<SearchView>(TabControl)?.SelectAdjacentResult(modifiers == ModifierKeys.Shift ? -1 : 1);
            e.Handled = true;
        }
    }

    /// <summary>
    /// The search box with its text selected, so typing replaces it.
    /// </summary>
    private void FocusSearchBox()
    {
        SearchBox.Focus();
        (SearchBox.Template.FindName("PART_EditableTextBox", SearchBox) as TextBox)?.SelectAll();
    }

    /// <summary>
    /// A focused button whose command runs is disabled until the command ends, e.g. the settings while their window is
    /// open, and a disabled element loses the focus: nothing in the window has it then, not even after the window of
    /// the settings closes, so no key reaches the window and its shortcuts (F1, Ctrl+Shift+P...) do nothing.
    /// The search box takes the focus then. Not when the focus is in a window within this one, such as the web view of
    /// the preview, which WPF does not see as a focused element.
    /// </summary>
    private void RestoreLostFocus()
    {
        if (IsActive && Keyboard.FocusedElement == null && NativeMethods.GetFocus() == new WindowInteropHelper(this).Handle)
            SearchBox.Focus();
    }

    #region Global shortcut

    private GlobalHotKeyRegistration? _globalHotKey;

    private void UpdateGlobalHotKey() =>
        _globalHotKey?.Update(_settings.Current.GlobalHotKeyEnabled, _settings.Current.GlobalHotKey);

    private IntPtr GlobalHotKeyHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (GlobalHotKeyRegistration.IsHotKeyMessage(msg, wParam))
        {
            handled = true;
            BringUpFromHotKey();
        }

        return IntPtr.Zero;
    }

    /// <summary>
    /// Shows the window in front, also when it is minimized or behind other windows, with the text of the clipboard in the search box.
    /// Windows lets the application which received the shortcut take the foreground.
    /// </summary>
    private void BringUpFromHotKey()
    {
        if (!BringUp())
            return;

        ViewModel.OnGlobalHotKey(ReadClipboardText());
        FocusSearchBox();
    }

    /// <summary>
    /// Shows the window in front, also when it is minimized or hidden in the notification area.
    /// </summary>
    /// <returns>False when an open dialog (e.g. the settings) came up instead: it keeps the window disabled.</returns>
    internal bool BringUp()
    {
        if (WindowState == WindowState.Minimized)
            SystemCommands.RestoreWindow(this);

        Show();

        foreach (Window owned in OwnedWindows)
        {
            if (owned.IsVisible)
            {
                owned.Activate();
                return false;
            }
        }

        Activate();
        return true;
    }

    /// <summary>
    /// The text of the clipboard, null when it holds none or another application keeps it open.
    /// </summary>
    private static string? ReadClipboardText()
    {
        try
        {
            return Clipboard.ContainsText() ? Clipboard.GetText() : null;
        }
        catch (ExternalException)
        {
            return null;
        }
    }

    #endregion

    #region Running in the background

    private TrayIcon? _trayIcon;

    /// <summary>
    /// Set by <see cref="Exit"/>: closing the window then ends the application instead of hiding it.
    /// </summary>
    private bool _exitRequested;

    /// <summary>
    /// The icon in the notification area while the application runs in the background, and the start with Windows.
    /// </summary>
    private void UpdateBackground()
    {
        if (_settings.Current.RunInBackground && _trayIcon == null)
            _trayIcon = new TrayIcon(() => BringUp(), Exit);
        else if (!_settings.Current.RunInBackground && _trayIcon != null)
        {
            _trayIcon.Dispose();
            _trayIcon = null;
        }

        UpdateCloseButton();

        if (StartupRegistration.Update(_settings.Current.RunInBackground && _settings.Current.StartWithWindows) is { } error)
            _messages.Warn(error);
    }

    /// <summary>
    /// Started with Windows: the window is created, so the global shortcut works, but stays hidden in the notification area.
    /// </summary>
    internal void StartInBackground() => new WindowInteropHelper(this).EnsureHandle();

    /// <summary>
    /// The close button hides the window while the application runs in the background, and tells so.
    /// </summary>
    private void UpdateCloseButton()
    {
        bool hides = _settings.Current.RunInBackground;
        CloseButton.ToolTip = hides ? "Hide to notification area (Ctrl+Q exits)" : "Close";
        HideMenuItem.Visibility = hides ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Ends the application also when it runs in the background: from the menu of the icon or of the close button,
    /// Ctrl+Q or the command palette.
    /// </summary>
    private void Exit()
    {
        _exitRequested = true;
        foreach (Window owned in OwnedWindows)
            owned.Close();
        Close();
    }

    /// <summary>
    /// Closing the window hides it while the application runs in the background; its handlers (saving the placement,
    /// stopping the automatic fetch) run only when it really closes, except the placement, which is kept for the next showing.
    /// </summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (_exitRequested || _trayIcon == null || !_settings.Current.RunInBackground)
        {
            base.OnClosing(e);
            return;
        }

        e.Cancel = true;
        SavePlacement();
        ViewModel.CommandPalette.Close();
        Hide();

        if (!_settings.Current.StillRunningShown)
        {
            _settings.Current.StillRunningShown = true;
            _trayIcon.ShowStillRunning(_settings.Current.GlobalHotKeyEnabled ? _settings.Current.GlobalHotKey : string.Empty);
        }

        // the application may run for days, until Windows ends it
        _settings.Save(_messages);
    }

    #endregion

    #region Command palette

    /// <summary>
    /// Where the focus was before the palette opened, it goes back there unless the command moved it elsewhere.
    /// </summary>
    private IInputElement? _focusBeforePalette;

    private void CommandPalettePopup_Opened(object? sender, EventArgs e)
    {
        // in the middle of the window, its top edge (with the margin of the shadow) just below the title bar
        var content = (FrameworkElement)CommandPalettePopup.Child;
        double width = content.Width + content.Margin.Left + content.Margin.Right;
        CommandPalettePopup.HorizontalOffset = Math.Max(0, (RootGrid.ActualWidth - width) / 2);
        CommandPalettePopup.VerticalOffset = TitleBar.ActualHeight - content.Margin.Top / 2;

        _focusBeforePalette = Keyboard.FocusedElement;
        CommandPaletteFilter.Focus();
        Keyboard.Focus(CommandPaletteFilter);

        AnimatePaletteOpening();
    }

    /// <summary>
    /// Fades the palette in as it slides a few pixels down into place; the slide stays within the margin of the shadow,
    /// which the popup's window has around the card. The palette closes at once, since the command or the window
    /// which follows is what the user waits for.
    /// </summary>
    private void AnimatePaletteOpening()
    {
        var fade = new DoubleAnimation(0, 1, Motion.Fast);
        var slide = new DoubleAnimation(-8, 0, Motion.Normal) { EasingFunction = Motion.Ease };
        CommandPaletteCard.BeginAnimation(OpacityProperty, fade);
        CommandPaletteCard.RenderTransform.BeginAnimation(TranslateTransform.YProperty, slide);
    }

    private void CommandPalettePopup_Closed(object? sender, EventArgs e)
    {
        // a command which opened a dialog or focused something else keeps its focus
        if (IsActive && (Keyboard.FocusedElement == null || Keyboard.FocusedElement == CommandPaletteFilter))
        {
            UIElement previous = _focusBeforePalette as UIElement is { IsVisible: true } visible ? visible : SearchBox;
            previous.Focus();
        }

        _focusBeforePalette = null;
    }

    private void CommandPaletteFilter_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var palette = ViewModel.CommandPalette;
        switch (e.Key)
        {
            case Key.Down:
                palette.MoveSelection(1);
                break;
            case Key.Up:
                palette.MoveSelection(-1);
                break;
            case Key.PageDown:
                palette.MoveSelection(10);
                break;
            case Key.PageUp:
                palette.MoveSelection(-10);
                break;
            case Key.Enter:
                palette.Execute();
                break;
            case Key.Escape:
                palette.Close();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void CommandPaletteList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CommandPaletteList.SelectedItem is { } selected)
            CommandPaletteList.ScrollIntoView(selected);
    }

    private void CommandPaletteList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(CommandPaletteList, source) is ListBoxItem { DataContext: PaletteCommand command })
        {
            ViewModel.CommandPalette.Execute(command);
            e.Handled = true;
        }
    }

    #endregion

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found)
                return found;
            if (FindVisualChild<T>(child) is T descendant)
                return descendant;
        }
        return null;
    }

    private void TabItem_Click(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Middle)
        {
            CloseTabItem(sender);
        }
    }

    private void CloseTabItem(object sender)
    {
        if (sender is FrameworkElement frameworkElement 
            && frameworkElement.DataContext is SearchViewModel searchResultsViewModel)
        {
            ViewModel.CloseTab(searchResultsViewModel);
        }
    }

    private void TabItem_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.Source is TabItem tabItem)
        {
            if (Mouse.PrimaryDevice.LeftButton == MouseButtonState.Pressed)
            {
                DragDrop.DoDragDrop(tabItem, tabItem, DragDropEffects.All);
            }
        }
    }

    private void TabItem_Drop(object sender, DragEventArgs e)
    {
        if (e.Source is TabItem targetTabItem &&
            e.Data.GetData(typeof(TabItem)) is TabItem sourceTabItem &&
            !targetTabItem.Equals(sourceTabItem))
        {
            var sourceSearchResults = (SearchViewModel)sourceTabItem.DataContext;
            var targetSearchResults = (SearchViewModel)targetTabItem.DataContext;

            ViewModel.SearchController.MoveTo(sourceSearchResults, targetSearchResults);
        }
    }
}
