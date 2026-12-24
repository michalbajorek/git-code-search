using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;
using System;

namespace GitCodeSearch.Tests;

public sealed class MessageBarViewModelTests
{
    private readonly RecordedDialogs _dialogs = new();
    private readonly RecordedLauncher _launcher = new();
    private readonly MessageBarViewModel _bar;

    public MessageBarViewModelTests() => _bar = new MessageBarViewModel(_dialogs, _launcher);

    private static UserMessage Error(string text) => new(MessageKind.Error, text);

    [Fact]
    public void ShowsTheNewestMessageAndThenTheOnesBefore()
    {
        _bar.Show(Error("first"));
        _bar.Show(Error("second"));

        Assert.Equal("second", _bar.Text);
        Assert.True(_bar.HasOthers);
        Assert.Equal("Close all (2)", _bar.CloseAllText);

        _bar.CloseCommand.Execute(null);
        Assert.Equal("first", _bar.Text);
        Assert.True(_bar.IsShown);
        Assert.False(_bar.HasOthers);

        _bar.CloseCommand.Execute(null);
        Assert.False(_bar.IsShown);
        // the bar still fades out
        Assert.Equal("first", _bar.Text);
    }

    [Fact]
    public void ClosesAllTheMessages()
    {
        _bar.Show(Error("first"));
        _bar.Show(Error("second"));

        _bar.CloseAllCommand.Execute(null);

        Assert.False(_bar.IsShown);
    }

    [Fact]
    public void CountsARepeatedMessage()
    {
        _bar.Show(Error("first"));
        Assert.Empty(_bar.RepeatText);

        _bar.Show(Error("second"));
        _bar.Show(Error("first"));

        Assert.Equal("first", _bar.Text);
        Assert.Equal("×2", _bar.RepeatText);
        Assert.Equal("Close all (2)", _bar.CloseAllText);
    }

    [Fact]
    public void StopsChangingWhenAnErrorRepeatsWithoutEnd()
    {
        for (int i = 0; i < MessageBarViewModel.MaxRepeats; i++)
            _bar.Show(Error("layout"));

        int changes = 0;
        _bar.PropertyChanged += (s, e) => changes++;
        _bar.Show(Error("layout"));

        Assert.Equal(0, changes);
        Assert.Equal("×99+", _bar.RepeatText);
    }

    [Fact]
    public void KeepsOnlyTheNewestMessages()
    {
        for (int i = 0; i <= MessageBarViewModel.MaxMessages; i++)
            _bar.Show(Error($"error {i}"));

        Assert.Equal($"error {MessageBarViewModel.MaxMessages}", _bar.Text);
        Assert.Equal($"Close all ({MessageBarViewModel.MaxMessages})", _bar.CloseAllText);
    }

    [Fact]
    public void AnInformationDoesNotComeBack()
    {
        _bar.Show(new UserMessage(MessageKind.Information, "nothing found"));
        _bar.Show(Error("error"));

        _bar.CloseCommand.Execute(null);

        Assert.False(_bar.IsShown);
    }

    [Fact]
    public void ShowsTheTextWithoutLineBreaks()
    {
        _bar.Show(Error("Not saved.\r\n\r\nThe file is open."));

        Assert.Equal("Not saved. The file is open.", _bar.Text);
    }

    [Fact]
    public void OpensTheDetailsAndTheLog()
    {
        var message = new UserMessage(MessageKind.Error, "error", nameof(InvalidOperationException));
        _bar.Show(message);

        _bar.ShowDetailsCommand.Execute(null);
        _bar.OpenLogCommand.Execute(null);

        Assert.Equal([message], _dialogs.Shown);
        Assert.Equal([AppLog.FilePath], _launcher.Opened);
    }
}
