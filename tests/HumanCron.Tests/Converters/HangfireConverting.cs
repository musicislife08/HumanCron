using HumanCron.Hangfire;
using HumanCron.Models;
using HumanCron.Parsing;
using NodaTime;

namespace HumanCron.Tests.Converters;

/// <summary>
/// Converts a phrase to Hangfire cron and asserts whether it was accepted, so that tests can check the outcome directly
/// </summary>
internal static class HangfireConverting
{
    /// <summary>The time from which <see cref="Matrix.PhraseRows"/> run. The conversion itself does not use it.</summary>
    public static readonly Instant Now = UnixConverting.Now;

    public static ParseResult<string> Convert(
        string phrase, string user = "UTC", TranslationMode mode = TranslationMode.Strict, TimeSpan? minInterval = null) =>
        HangfireCronConverter.Create().ToHangfireCron(phrase, new ScheduleParserOptions
        {
            TimeZone = DateTimeZoneProviders.Tzdb[user], Mode = mode, MinInterval = minInterval
        });

    public static ParseResult<string>.Success Accept(string phrase, string user = "UTC", TranslationMode mode = TranslationMode.Strict)
    {
        var result = Convert(phrase, user, mode);

        Assert.That(result, Is.TypeOf<ParseResult<string>.Success>(), $"'{phrase}' from {user}: {result}");
        return (ParseResult<string>.Success)result;
    }

    public static string Refuse(
        string phrase, ParseErrorReason reason = ParseErrorReason.NotSupportedByTarget, TranslationMode mode = TranslationMode.Strict)
    {
        var result = Convert(phrase, mode: mode);

        Assert.That(result, Is.TypeOf<ParseResult<string>.Error>(), $"'{phrase}': {result}");
        var error = (ParseResult<string>.Error)result;
        Assert.That(error.Reason, Is.EqualTo(reason), error.Message);
        return error.Message;
    }
}
