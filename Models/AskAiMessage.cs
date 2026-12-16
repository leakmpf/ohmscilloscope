namespace ohmscilloscope.Models;

/// <summary>One message in the Ask AI menu: from the user, or from the assistant.</summary>
public sealed record AskAiMessage(string Text, bool IsFromUser);
