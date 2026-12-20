using GitCodeSearch.ViewModels;
using System.Collections.Generic;

namespace GitCodeSearch.Tests;

/// <summary>
/// Keeps what the user would be told, and answers every question with <paramref name="answer"/>.
/// </summary>
internal sealed class RecordedMessages(bool answer = false) : IUserMessages
{
    public List<string> Informed { get; } = [];
    public List<string> Warned { get; } = [];
    public List<string> Errored { get; } = [];
    public List<string> Asked { get; } = [];

    public void Inform(string message) => Informed.Add(message);

    public void Warn(string message) => Warned.Add(message);

    public void Error(string message) => Errored.Add(message);

    public bool Confirm(string question)
    {
        Asked.Add(question);
        return answer;
    }
}
