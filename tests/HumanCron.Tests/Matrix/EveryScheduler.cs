using HumanCron.Models;
using HumanCron.Parsing;
using HumanCron.Tests.Converters;
using Quartz;

namespace HumanCron.Tests.Matrix;

/// <summary>
/// One phrase on each scheduler, by the name that its messages use. Text for Quartz is the cron text, the recurrence rule or the kind of trigger.
/// </summary>
internal static class EveryScheduler
{
    public static readonly string[] Names = ["Unix cron", "NCrontab", "Hangfire", "Quartz"];

    public static ParseResult<string> Convert(
        string phrase, string scheduler, TranslationMode mode = TranslationMode.Strict, TimeSpan? minInterval = null) => scheduler switch
    {
        "Unix cron" => UnixConverting.Convert(phrase, mode: mode, minInterval: minInterval),
        "NCrontab" => NCrontabConverting.Convert(phrase, mode: mode, minInterval: minInterval),
        "Hangfire" => HangfireConverting.Convert(phrase, mode: mode, minInterval: minInterval),
        _ => QuartzConverting.Convert(phrase, mode: mode, minInterval: minInterval) switch
        {
            ParseResult<IScheduleBuilder>.Success success => new ParseResult<string>.Success(Text(success.Value.Build())) { Warnings = success.Warnings },
            var error => new ParseResult<string>.Error(((ParseResult<IScheduleBuilder>.Error)error).Message, ((ParseResult<IScheduleBuilder>.Error)error).Reason)
        }
    };

    public static ParseResult<string>.Success Accept(string phrase, string scheduler, TranslationMode mode = TranslationMode.Strict)
    {
        var result = Convert(phrase, scheduler, mode);

        Assert.That(result, Is.TypeOf<ParseResult<string>.Success>(), $"{scheduler} '{phrase}': {result}");
        return (ParseResult<string>.Success)result;
    }

    public static string Refuse(string phrase, string scheduler, ParseErrorReason reason = ParseErrorReason.NotSupportedByTarget)
    {
        var result = Convert(phrase, scheduler);

        Assert.That(result, Is.TypeOf<ParseResult<string>.Error>(), $"{scheduler} '{phrase}': {result}");
        var error = (ParseResult<string>.Error)result;
        Assert.That(error.Reason, Is.EqualTo(reason), error.Message);
        return error.Message;
    }

    private static string Text(ITrigger trigger) => trigger switch
    {
        ICronTrigger { CronExpressionString: { } cron } => cron,
        IRecurrenceTrigger { RecurrenceRule: { } rule } => rule,
        _ => trigger.GetType().Name
    };
}
