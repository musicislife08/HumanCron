namespace HumanCron.Tests.Documentation;

/// <summary>A fenced code block of a document</summary>
/// <param name="Line">The line of the opening fence, counted from 1</param>
/// <param name="Language">The word after the opening fence, or an empty text</param>
internal sealed record MarkdownCodeBlock(int Line, string Language, string Text);
