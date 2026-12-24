namespace GitCodeSearch.ViewModels;

internal enum MessageKind
{
    Information,
    Warning,
    Error,
    Question,
}

/// <param name="Details">The error with its stack trace, null for a message without one.</param>
internal sealed record UserMessage(MessageKind Kind, string Text, string? Details = null)
{
    public bool HasDetails => Details != null;
}
