using HumanCron.Models;

namespace HumanCron.Tests.Documentation;

/// <summary>
/// What a conversion returned, in the words the documents use. Either Text or Error is set.
/// </summary>
internal sealed record DocumentedResult(string? Text, string? Error, ParseErrorReason? Reason, IReadOnlyList<ParseWarning> Warnings)
{
    public static DocumentedResult From<T>(ParseResult<T> result, Func<T, string> describe) => result switch
    {
        ParseResult<T>.Success success => new DocumentedResult(describe(success.Value), null, null, success.Warnings),
        ParseResult<T>.Error error => new DocumentedResult(null, error.Message, error.Reason, []),
        _ => throw new InvalidOperationException($"Unknown result: {result}")
    };

    public string Warning => Warnings.Count == 0 ? "none" : string.Join(' ', Warnings.Select(warning => warning.Message));

    public override string ToString() => Text ?? $"refused ({Reason}): {Error}";
}
