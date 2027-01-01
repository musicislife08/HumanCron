using HumanCron.Converters.Unix;
using HumanCron.Formatting;
using HumanCron.Models;
using HumanCron.Parsing;
using NodaTime;
using NodaTime.Testing;

namespace HumanCron.Tests.Converters;

/// <summary>
/// Converts a phrase to Unix cron and asserts whether it was accepted, so that tests can check the outcome directly
/// </summary>
internal static class UnixConverting
{
    /// <summary>The conversion time of <see cref="Matrix.PhraseRows"/></summary>
    public static readonly Instant Now = Instant.FromUtc(2027, 1, 5, 12, 0);

    public static ParseResult<string> Convert(
        string phrase, string user = "UTC", string server = "UTC",
        TranslationMode mode = TranslationMode.Strict, TimeSpan? minInterval = null, Instant? now = null)
    {
        var converter = new UnixCronConverter(
            new NaturalLanguageParser(), new NaturalLanguageFormatter(), new FakeClock(now ?? Now), DateTimeZoneProviders.Tzdb[server]);

        return converter.ToCron(phrase, new ScheduleParserOptions
        {
            TimeZone = DateTimeZoneProviders.Tzdb[user], Mode = mode, MinInterval = minInterval
        });
    }

    public static ParseResult<string>.Success Accept(
        string phrase, string user = "UTC", string server = "UTC", Instant? now = null, TranslationMode mode = TranslationMode.Strict)
    {
        var result = Convert(phrase, user, server, mode, now: now);

        Assert.That(result, Is.TypeOf<ParseResult<string>.Success>(), $"'{phrase}' from {user} to {server}: {result}");
        return (ParseResult<string>.Success)result;
    }

    public static string Refuse(
        string phrase, string user = "UTC", string server = "UTC",
        ParseErrorReason reason = ParseErrorReason.NotSupportedByTarget, TranslationMode mode = TranslationMode.Strict, Instant? now = null)
    {
        var result = Convert(phrase, user, server, mode, now: now);

        Assert.That(result, Is.TypeOf<ParseResult<string>.Error>(), $"'{phrase}' from {user} to {server}: {result}");
        var error = (ParseResult<string>.Error)result;
        Assert.That(error.Reason, Is.EqualTo(reason), error.Message);
        return error.Message;
    }
}
