using GitCodeSearch.ViewModels;
using System;

namespace GitCodeSearch.Tests;

/// <summary>
/// Whether <see cref="UserMessages"/> shows a message in the bar or in a dialog.
/// </summary>
public sealed class MessageRoutingTests
{
    private static (UserMessages Messages, MessageBarViewModel Bar) Create(RecordedDialogs dialogs)
    {
        var bar = new MessageBarViewModel(dialogs, new RecordedLauncher());
        return (new UserMessages(bar, dialogs), bar);
    }

    [Fact]
    public void ShowsAMessageInTheBar()
    {
        var dialogs = new RecordedDialogs();
        var (messages, bar) = Create(dialogs);

        messages.Warn("warning");

        Assert.Equal(new UserMessage(MessageKind.Warning, "warning"), bar.Current);
        Assert.Empty(dialogs.Shown);
    }

    [Fact]
    public void ShowsAMessageInADialogOverTheSettings()
    {
        var dialogs = new RecordedDialogs { IsMessageBarBlocked = true };
        var (messages, bar) = Create(dialogs);

        messages.Inform("information");

        Assert.Equal([new UserMessage(MessageKind.Information, "information")], dialogs.Shown);
        Assert.False(bar.IsShown);
    }

    [Fact]
    public void ShowsTheTypeOfAnErrorOnlyInTheDetails()
    {
        var (messages, bar) = Create(new RecordedDialogs());

        messages.Error(new InvalidOperationException("It failed."));

        Assert.Equal("It failed.", bar.Text);
        Assert.Contains(nameof(InvalidOperationException), bar.Current?.Details, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AsksInADialog(bool answer)
    {
        var dialogs = new RecordedDialogs(answer);
        var (messages, bar) = Create(dialogs);

        Assert.Equal(answer, messages.Confirm("Open it?"));
        Assert.Equal(["Open it?"], dialogs.Asked);
        Assert.False(bar.IsShown);
    }
}
