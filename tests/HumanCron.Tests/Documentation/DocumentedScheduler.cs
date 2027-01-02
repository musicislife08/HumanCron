using HumanCron.Converters.Unix;
using HumanCron.Hangfire;
using HumanCron.Models;
using HumanCron.NCrontab.Converters;
using HumanCron.Parsing;
using HumanCron.Tests.Converters;
using NodaTime;
using NodaTime.Testing;
using Quartz;

namespace HumanCron.Tests.Documentation;

/// <summary>
/// A scheduler by the name the documents use, with its converter in both directions. It is January 5, 2027, and the server is in UTC
/// unless an example says otherwise.
/// </summary>
internal sealed record DocumentedScheduler(
    string Name,
    Func<string, ScheduleParserOptions, DocumentedResult> ToSchedule,
    Func<string, DateTimeZone, DateTimeZone, DocumentedResult> ToText)
{
    public static readonly DocumentedScheduler Unix = new(
        "Unix",
        (phrase, options) => DocumentedResult.From(
            new UnixCronConverter(new NaturalLanguageParser(), new FakeClock(UnixConverting.Now), DateTimeZone.Utc).ToCron(phrase, options), text => text),
        (cron, server, reader) => DocumentedResult.From(
            new UnixCronConverter(new NaturalLanguageParser(), new FakeClock(UnixConverting.Now), server).ToNaturalLanguage(cron, reader), text => text));

    public static readonly DocumentedScheduler NCrontab = new(
        "NCrontab",
        (phrase, options) => DocumentedResult.From(
            new NCrontabConverter(new NaturalLanguageParser(), new FakeClock(UnixConverting.Now), DateTimeZone.Utc).ToNCrontab(phrase, options), text => text),
        (cron, server, reader) => DocumentedResult.From(
            new NCrontabConverter(new NaturalLanguageParser(), new FakeClock(UnixConverting.Now), server).ToNaturalLanguage(cron, reader), text => text));

    public static readonly DocumentedScheduler Hangfire = new(
        "Hangfire",
        (phrase, options) => DocumentedResult.From(HangfireCronConverter.Create().ToHangfireCron(phrase, options), text => text),
        (cron, job, reader) => DocumentedResult.From(
            new HangfireCronConverter(new NaturalLanguageParser(), new FakeClock(UnixConverting.Now)).ToNaturalLanguage(cron, job, reader), text => text));

    public static readonly DocumentedScheduler Quartz = new(
        "Quartz",
        (phrase, options) => DocumentedResult.From(QuartzConverting.Converter().CreateTriggerBuilder(phrase, options), builder => Describe(builder.Build())),
        (cron, zone, reader) => DocumentedResult.From(
            QuartzConverting.Converter().ToNaturalLanguage(
                TriggerBuilder.Create()
                    .WithSchedule(CronScheduleBuilder.Create(cron).InTimeZone(TimeZoneInfo.FindSystemTimeZoneById(zone.Id)))
                    .StartAt(UnixConverting.Now.ToDateTimeOffset()).Build(),
                reader),
            text => text));

    public static readonly IReadOnlyList<DocumentedScheduler> All = [Unix, NCrontab, Hangfire, Quartz];

    public DocumentedResult Convert(string phrase, TranslationMode mode = TranslationMode.Strict) =>
        ToSchedule(phrase, new ScheduleParserOptions { TimeZone = DateTimeZone.Utc, Mode = mode });

    private static string Describe(ITrigger trigger) => trigger switch
    {
        ICronTrigger { CronExpressionString: { } cron } => cron,
        IRecurrenceTrigger => "recurrence rule",
        ICalendarIntervalTrigger => "calendar interval",
        _ => trigger.GetType().Name
    };
}
