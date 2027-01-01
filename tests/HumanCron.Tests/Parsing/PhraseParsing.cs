using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using NodaTime;

namespace HumanCron.Tests.Parsing;

/// <summary>
/// Parses a phrase and asserts whether it was accepted, so that tests can check the outcome directly
/// </summary>
internal static class PhraseParsing
{
    public static ScheduleSpec Accept(string phrase, TranslationMode mode = TranslationMode.Strict)
    {
        var result = Parse(phrase, mode);

        Assert.That(result, Is.TypeOf<ParseResult<ScheduleSpec>.Success>(), $"'{phrase}' in {mode}: {result}");
        return ((ParseResult<ScheduleSpec>.Success)result).Value;
    }

    public static string Refuse(string phrase, TranslationMode mode = TranslationMode.Strict)
    {
        var result = Parse(phrase, mode);

        Assert.That(result, Is.TypeOf<ParseResult<ScheduleSpec>.Error>(), $"'{phrase}' in {mode}: {result}");
        var error = (ParseResult<ScheduleSpec>.Error)result;
        Assert.That(error.Reason, Is.EqualTo(ParseErrorReason.NotUnderstood));
        return error.Message;
    }

    private static ParseResult<ScheduleSpec> Parse(string phrase, TranslationMode mode) =>
        new NaturalLanguageParser().Parse(phrase, new ScheduleParserOptions { TimeZone = DateTimeZone.Utc, Mode = mode });
}
