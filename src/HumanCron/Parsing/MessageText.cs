namespace HumanCron.Parsing;

/// <summary>
/// Prepares the user's text for messages
/// </summary>
internal static class MessageText
{
    private const int LongestQuote = 80;

    /// <summary>
    /// Keep a message readable when the input is very long
    /// </summary>
    public static string Shorten(string text) =>
        text.Length <= LongestQuote ? text : $"{text[..LongestQuote]}...";
}
