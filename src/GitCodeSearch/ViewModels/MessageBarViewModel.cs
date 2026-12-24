using GitCodeSearch.Services;
using GitCodeSearch.Utilities;
using System;
using System.Collections.Generic;
using System.Windows.Input;

namespace GitCodeSearch.ViewModels;

/// <summary>
/// The message bar of the main window. The newest message is shown, as it answers what the user has just done;
/// closing it brings back the one before.
/// </summary>
internal sealed class MessageBarViewModel(IMessageDialogs dialogs, IShellLauncher shellLauncher) : ViewModelBase
{
    /// <summary>
    /// Nobody closes more messages one by one; the older errors are in the log.
    /// </summary>
    internal const int MaxMessages = 20;

    internal const int MaxRepeats = 99;

    /// <summary>
    /// The newest one is the last.
    /// </summary>
    private readonly List<Entry> _entries = [];

    private sealed record Entry(UserMessage Message, int Repeats);

    public bool IsShown => _entries.Count > 0;

    /// <summary>
    /// The message shown now. It stays after the bar is closed, so that the bar does not get empty while it fades out.
    /// </summary>
    public UserMessage? Current
    {
        get;
        private set => SetField(ref field, value);
    }

    /// <summary>
    /// The text without its line breaks, which would make the bar high.
    /// </summary>
    public string Text => Current == null
        ? string.Empty
        : string.Join(' ', Current.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    /// <summary>
    /// How many times the message came, empty for once.
    /// </summary>
    public string RepeatText
    {
        get;
        private set => SetField(ref field, value);
    } = string.Empty;

    public bool HasOthers => _entries.Count > 1;

    /// <summary>
    /// The button which closes all the messages tells how many there are.
    /// </summary>
    public string CloseAllText => $"Close all ({_entries.Count})";

    public ICommand CloseCommand => field ??= new RelayCommand(Close);
    public ICommand CloseAllCommand => field ??= new RelayCommand(CloseAll);
    public ICommand ShowDetailsCommand => field ??= new RelayCommand(ShowDetails);
    public ICommand OpenLogCommand => field ??= new RelayCommand(() => shellLauncher.OpenFileInDefaultProgram(AppLog.FilePath));

    public void Show(UserMessage message)
    {
        int index = _entries.FindIndex(e => e.Message.Kind == message.Kind && e.Message.Text == message.Text);
        int repeats = index < 0 ? 1 : _entries[index].Repeats + 1;

        // An error of the layout comes back with every layout pass, and a change of the bar causes the next one:
        // a bar which no longer changes ends the circle.
        if (repeats > MaxRepeats && index == _entries.Count - 1)
            return;

        if (index >= 0)
            _entries.RemoveAt(index);

        // an information would close by itself, it does not come back after a newer message
        _entries.RemoveAll(e => e.Message.Kind == MessageKind.Information);

        if (_entries.Count == MaxMessages)
            _entries.RemoveAt(0);

        _entries.Add(new Entry(message, Math.Min(repeats, MaxRepeats)));
        Update();
    }

    public void Close()
    {
        if (_entries.Count > 0)
            _entries.RemoveAt(_entries.Count - 1);

        Update();
    }

    private void CloseAll()
    {
        _entries.Clear();
        Update();
    }

    private void ShowDetails()
    {
        if (Current != null)
            dialogs.Show(Current, showDetails: true);
    }

    private void Update()
    {
        if (_entries.Count > 0)
        {
            var (message, repeats) = _entries[^1];
            RepeatText = repeats switch
            {
                1 => string.Empty,
                MaxRepeats => $"×{MaxRepeats}+",
                _ => $"×{repeats}",
            };
            Current = message;
            RaisePropertyChanged(nameof(Text));
        }

        RaisePropertyChanged(nameof(HasOthers));
        RaisePropertyChanged(nameof(CloseAllText));
        RaisePropertyChanged(nameof(IsShown));
    }
}
