using GitCodeSearch.ViewModels;
using System.Collections.Generic;

namespace GitCodeSearch.Tests;

/// <summary>
/// Keeps the messages which would open a dialog, and answers every question with <paramref name="answer"/>.
/// </summary>
internal sealed class RecordedDialogs(bool answer = false) : IMessageDialogs
{
    public List<UserMessage> Shown { get; } = [];
    public List<string> Asked { get; } = [];

    public bool IsMessageBarBlocked { get; set; }

    public void Show(UserMessage message, bool showDetails = false) => Shown.Add(message);

    public bool Ask(string question)
    {
        Asked.Add(question);
        return answer;
    }
}
