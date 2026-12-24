using GitCodeSearch.ViewModels;
using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;

namespace GitCodeSearch.Views;

/// <summary>
/// Shows <see cref="MessageBarViewModel"/>. An information closes by itself, a warning and an error wait for the user.
/// </summary>
internal partial class MessageBarView : UserControl
{
    private readonly DispatcherTimer _closeTimer = new() { Interval = TimeSpan.FromSeconds(6) };

    public MessageBarView()
    {
        InitializeComponent();
        _closeTimer.Tick += CloseTimer_Tick;
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is MessageBarViewModel previous)
            previous.PropertyChanged -= ViewModel_PropertyChanged;

        if (e.NewValue is MessageBarViewModel viewModel)
        {
            viewModel.PropertyChanged += ViewModel_PropertyChanged;
            // a message may come before the window, e.g. that the settings could not be read
            Update(viewModel);
        }
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // raised last for every change of the bar
        if (e.PropertyName == nameof(MessageBarViewModel.IsShown))
            Update((MessageBarViewModel)sender!);
    }

    private void Update(MessageBarViewModel viewModel)
    {
        _closeTimer.Stop();

        if (!viewModel.IsShown)
            return;

        if (viewModel.Current?.Kind == MessageKind.Information)
            _closeTimer.Start();

        // screen readers read the message, although the focus stays where it is
        UIElementAutomationPeer.CreatePeerForElement(MessageText).RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void CloseTimer_Tick(object? sender, EventArgs e)
    {
        // read now, or not seen yet: the window is hidden in the notification area; the timer tries again
        if (!IsVisible || IsMouseOver || IsKeyboardFocusWithin)
            return;

        _closeTimer.Stop();
        (DataContext as MessageBarViewModel)?.Close();
    }
}
