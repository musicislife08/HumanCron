using HumanCron.Formatting;
using HumanCron.Models;
using HumanCron.Parsing;
using HumanCron.Quartz.Converters;
using NodaTime;
using NodaTime.Testing;
using Quartz;
using Quartz.Extensibility;

namespace HumanCron.Tests.Converters;

/// <summary>
/// Converts a phrase to a Quartz trigger, asserts whether it was accepted, and runs the trigger the way Quartz does
/// </summary>
internal static class QuartzConverting
{
    /// <summary>The conversion time of <see cref="Matrix.PhraseRows"/></summary>
    public static readonly Instant Now = UnixConverting.Now;

    public static QuartzScheduleConverter Converter(Instant? now = null) => new(
        new NaturalLanguageParser(), new NaturalLanguageFormatter(), new FakeClock(now ?? Now), DateTimeZone.Utc);

    public static ParseResult<IScheduleBuilder> Convert(
        string phrase, string user = "UTC", TranslationMode mode = TranslationMode.Strict, TimeSpan? minInterval = null, Instant? now = null) =>
        Converter(now).ToQuartzSchedule(phrase, Options(user, mode, minInterval));

    public static ParseResult<TriggerBuilder<IJob>> ConvertToTrigger(
        string phrase, string user = "UTC", TranslationMode mode = TranslationMode.Strict, TimeSpan? minInterval = null, Instant? now = null) =>
        Converter(now).CreateTriggerBuilder(phrase, Options(user, mode, minInterval));

    public static ParseResult<IScheduleBuilder>.Success Accept(
        string phrase, string user = "UTC", Instant? now = null, TranslationMode mode = TranslationMode.Strict)
    {
        var result = Convert(phrase, user, mode, now: now);

        Assert.That(result, Is.TypeOf<ParseResult<IScheduleBuilder>.Success>(), $"'{phrase}' in {user}: {result}");
        return (ParseResult<IScheduleBuilder>.Success)result;
    }

    /// <summary>
    /// The trigger of CreateTriggerBuilder. When HumanCron sets no start time, it starts at the conversion time
    /// instead of the time of the computer that runs the test.
    /// </summary>
    public static IOperableTrigger AcceptTrigger(
        string phrase, string user = "UTC", Instant? now = null, TranslationMode mode = TranslationMode.Strict)
    {
        var result = ConvertToTrigger(phrase, user, mode, now: now);

        Assert.That(result, Is.TypeOf<ParseResult<TriggerBuilder<IJob>>.Success>(), $"'{phrase}' in {user}: {result}");
        var builder = ((ParseResult<TriggerBuilder<IJob>>.Success)result).Value;
        if (!NeedsStartTime(Accept(phrase, user, now, mode)))
        {
            builder.StartAt((now ?? Now).ToDateTimeOffset());
        }

        return (IOperableTrigger)builder.Build();
    }

    public static bool NeedsStartTime(ParseResult<IScheduleBuilder>.Success success) =>
        success.Warnings.Any(warning => warning.Kind == ParseWarningKind.StartTimeRequired);

    public static string Refuse(
        string phrase, ParseErrorReason reason = ParseErrorReason.NotSupportedByTarget,
        TranslationMode mode = TranslationMode.Strict, Instant? now = null, string user = "UTC")
    {
        var result = Convert(phrase, user, mode, now: now);

        Assert.That(result, Is.TypeOf<ParseResult<IScheduleBuilder>.Error>(), $"'{phrase}': {result}");
        var error = (ParseResult<IScheduleBuilder>.Error)result;
        Assert.That(error.Reason, Is.EqualTo(reason), error.Message);
        return error.Message;
    }

    /// <summary>
    /// The instants at which Quartz runs the trigger, in order
    /// </summary>
    public static IEnumerable<Instant> Runs(IOperableTrigger trigger)
    {
        for (var next = trigger.ComputeFirstFireTimeUtc(null); next is { } run; next = trigger.NextFireTimeUtc)
        {
            yield return Instant.FromDateTimeOffset(run);
            trigger.Triggered(null);
        }
    }

    public static IReadOnlyList<LocalDateTime> LocalRuns(IOperableTrigger trigger, string user, int count) =>
        Runs(trigger).Take(count).Select(run => run.InZone(DateTimeZoneProviders.Tzdb[user]).LocalDateTime).ToList();

    private static ScheduleParserOptions Options(string user, TranslationMode mode, TimeSpan? minInterval) =>
        new() { TimeZone = DateTimeZoneProviders.Tzdb[user], Mode = mode, MinInterval = minInterval };
}
