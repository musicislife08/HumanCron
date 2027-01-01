namespace HumanCron.Cron;

/// <summary>
/// A phrase to suggest in a message
/// </summary>
/// <param name="Phrase">The phrase, which compiles</param>
/// <param name="Note">What it changes besides what the message already says, or null</param>
internal sealed record PhraseSuggestion(string Phrase, string? Note);
