using HumanCron.Cron;
using HumanCron.Models;
using HumanCron.Parsing;
using HumanCron.Tests.Converters;
using HumanCron.Tests.Cron;
using HumanCron.Tests.Engines;
using NodaTime;
using Quartz;

namespace HumanCron.Tests.Matrix;

/// <summary>
/// "every monday between 10pm and 6am" means Monday night until Tuesday morning. Every scheduler has only the hours of Monday itself, so a window that
/// continues in the next day, hour or month is exact only when it may continue there.
/// </summary>
[TestFixture]
public class WrappedWindowTests
{
    private static readonly string[] Schedulers = ["Unix cron", "NCrontab", "Hangfire", "Quartz"];

    private static ParseResult<string> Convert(string phrase, string scheduler, TranslationMode mode = TranslationMode.Strict) => scheduler switch
    {
        "Unix cron" => UnixConverting.Convert(phrase, mode: mode),
        "NCrontab" => NCrontabConverting.Convert(phrase, mode: mode),
        "Hangfire" => HangfireConverting.Convert(phrase, mode: mode),
        _ => QuartzConverting.Convert(phrase, mode: mode) switch
        {
            ParseResult<IScheduleBuilder>.Success success => new ParseResult<string>.Success(success.Value.GetType().Name) { Warnings = success.Warnings },
            var error => new ParseResult<string>.Error(((ParseResult<IScheduleBuilder>.Error)error).Message, ((ParseResult<IScheduleBuilder>.Error)error).Reason)
        }
    };

    private static string Refuse(string phrase, string scheduler)
    {
        var result = Convert(phrase, scheduler);

        Assert.That(result, Is.TypeOf<ParseResult<string>.Error>(), $"{scheduler} '{phrase}': {result}");
        var error = (ParseResult<string>.Error)result;
        Assert.That(error.Reason, Is.EqualTo(ParseErrorReason.NotSupportedByTarget), error.Message);
        return error.Message;
    }

    [TestCase("every monday between 10pm and 6am",
        "The time between 10pm and 6am goes past midnight, but {0} only runs on the days that the phrase chooses. " +
        "It would run every hour from 12am to 6am and from 10pm to 11pm, every Monday. If that is fine, use \"every monday at hours 0-6,22,23\".")]
    [TestCase("every day between hours 22 and 6 in january",
        "The time between 10pm and 6am goes past midnight, but {0} only runs on the days that the phrase chooses. " +
        "It would run every hour from 12am to 6am and from 10pm to 11pm, every day in January. If that is fine, use \"every day in january at hours 0-6,22,23\".")]
    [TestCase("every 3 hours between 10pm and 6am on monday",
        "The time between 10pm and 6am goes past midnight, but {0} only runs on the days that the phrase chooses. " +
        "It would run every Monday at 1am, 4am and 10pm. If that is fine, use \"every day on monday at hours 1,4,22\".")]
    [TestCase("every 15 minutes between 10pm and 6am on monday",
        "The time between 10pm and 6am goes past midnight, but {0} only runs on the days that the phrase chooses. " +
        "It would run every 15 minutes from 12am to 5:45am and from 10pm to 11:45pm, every Monday. If that is fine, use \"every 15 minutes at hours 0-5,22,23 on monday\".")]
    [TestCase("every month between the 25th and 5th in january at 9am",
        "The days between the 25th and 5th go past the end of the month, but {0} only runs in the months that the phrase chooses. " +
        "It would run every year on the 1st to 5th and 25th to 31st of January at 9am. If that is fine, use \"every month on the 1-5,25-31 in january at 9am\".")]
    [TestCase("every 3 months between the 25th and 5th",
        "The days between the 25th and 5th go past the end of the month, but {0} only runs in the months that the phrase chooses. " +
        "It would run every year on the 1st to 5th and 25th to 31st of January, April, July and October at 12am, where these dates exist. " +
        "If that is fine, use \"every 3 months on the 1-5,25-31\".")]
    [TestCase("every day at 9am between minutes 45 and 15",
        "The minutes between 45 and 15 go past the end of the hour, but {0} only runs in the hours that the phrase chooses. " +
        "It would run at minutes 0 to 15 and 45 to 59 of every hour from 9am to 9:59am. If that is fine, use \"every day at minutes 0-15,45-59 at 9am\".")]
    public void Strict_RefusesAWindowThatCannotContinue(string phrase, string message)
    {
        foreach (var scheduler in Schedulers)
        {
            Assert.That(Refuse(phrase, scheduler), Is.EqualTo(string.Format(message, scheduler)));
        }
    }

    [TestCase("every day between 10pm and 6am in year 2027")]
    [TestCase("every month on the 15th between 10pm and 6am")]
    [TestCase("every month on last day between 10pm and 6am")]
    [TestCase("every 2 weeks on friday between 10pm and 6am")]
    [TestCase("every 2 days between hours 22 and 6")]
    [TestCase("every 5 months between the 25th and 5th")]
    [TestCase("every 2 years between the 25th and 5th")]
    [TestCase("every day between the 25th and 5th in year 2027")]
    [TestCase("every hour on monday between minutes 45 and 15")]
    [TestCase("every 2 hours between minutes 45 and 15")]
    [TestCase("every 5 minutes between 45 and 15 of each hour between hours 9 and 17")]
    public void Quartz_RefusesInAllItsForms(string phrase) => Assert.That(Refuse(phrase, "Quartz"), Does.Contain("only runs").And.Contain("It would run "));

    [TestCase("every day between 10pm and 6am", "0 0-6,22,23 * * *")]
    [TestCase("every 15 minutes between hours 22 and 6", "*/15 0-6,22,23 * * *")]
    [TestCase("every 3 hours between 10pm and 6am", "0 1,4,22 * * *")]
    [TestCase("every day between the 25th and 5th", "0 0 1-5,25-31 * *")]
    [TestCase("every month between the 25th and 5th at 9am", "0 9 1-5,25-31 * *")]
    [TestCase("every 10 minutes between 45 and 15 of each hour", "5,15,45,55 * * * *")]
    [TestCase("every hour between minutes 45 and 15", "0-15,45-59 * * * *")]
    // Nothing of these runs after midnight
    [TestCase("every 10 hours between 10pm and 6am on monday", "0 22 * * 1")]
    [TestCase("every 15 minutes between hours 22 and 23 on monday", "*/15 22,23 * * 1")]
    public void Strict_AcceptsAWindowThatCanContinue(string phrase, string cron)
    {
        Assert.That(UnixConverting.Accept(phrase).Value, Is.EqualTo(cron));
        Assert.That(UnixConverting.Accept(phrase, mode: TranslationMode.Relaxed).Value, Is.EqualTo(cron));
        Assert.That(UnixConverting.Accept(phrase, mode: TranslationMode.Relaxed).Warnings, Is.Empty);
        QuartzConverting.Accept(phrase);
    }

    [Test]
    public void SkippedDays_HaveNoNightInOnePiece() => Assert.That(
        Refuse("every 10 days between 10pm and 6am at minutes 0,30", "Quartz"),
        Does.Contain("It would run every 30 minutes from 12am to 5:30am and from 10pm to 11:30pm, every 10 days."));

    /// <summary>
    /// Both modes name the days of one weekend in their order
    /// </summary>
    [TestCase("every 2 weeks on weekends between 10pm and 6am", "every 2 weeks on Saturday and Sunday.")]
    [TestCase("every 2 weeks on friday-monday between 10pm and 6am", "every 2 weeks on Friday, Saturday, Sunday and Monday.")]
    [TestCase("every 2 weeks on sunday,wednesday between 10pm and 6am", "every 2 weeks on Sunday and Wednesday.")]
    public void CountedRow_IsNamedInItsOrder(string phrase, string days)
    {
        Assert.That(Refuse(phrase, "Quartz"), Does.Contain(days));
        Assert.That(QuartzConverting.Accept(phrase, mode: TranslationMode.Relaxed).Warnings[0].Message, Does.Contain(days));
    }

    /// <summary>
    /// Nothing else helps here: another window would end sooner
    /// </summary>
    [Test]
    public void ClosingHour_KeepsItsOwnMessage() => Assert.That(
        Refuse("every 15 minutes between 10pm and 12am on monday", "Unix cron"), Does.Contain("would also run at 12:15am").And.Contain("between hours 22 and 23"));

    [TestCase("every monday between 10pm and 6am", "0 0-6,22,23 * * 1",
        "The time between 10pm and 6am goes past midnight, but Unix cron only runs on the days that the phrase chooses. " +
        "This runs every hour from 12am to 6am and from 10pm to 11pm, every Monday.")]
    [TestCase("every day between the 25th and 5th in january", "0 0 1-5,25-31 1 *",
        "The days between the 25th and 5th go past the end of the month, but Unix cron only runs in the months that the phrase chooses. " +
        "This runs every year on the 1st to 5th and 25th to 31st of January.")]
    [TestCase("every day at 9am between minutes 45 and 15", "0-15,45-59 9 * * *",
        "The minutes between 45 and 15 go past the end of the hour, but Unix cron only runs in the hours that the phrase chooses. " +
        "This runs at minutes 0 to 15 and 45 to 59 of every hour from 9am to 9:59am.")]
    public void Relaxed_RunsByDateAndSaysSo(string phrase, string cron, string warning)
    {
        var result = UnixConverting.Accept(phrase, mode: TranslationMode.Relaxed);

        Assert.That(result.Value, Is.EqualTo(cron));
        Assert.That(result.Warnings, Is.EqualTo(new[] { new ParseWarning(ParseWarningKind.Adjusted, warning) }));
    }

    [TestCase("every monday between 10pm and 6am")]
    [TestCase("every 2 weeks on friday between 10pm and 6am")]
    [TestCase("every 2 days between hours 22 and 6")]
    [TestCase("every 5 months between the 25th and 5th")]
    public void RelaxedQuartz_SaysSoInAllItsForms(string phrase)
    {
        var result = QuartzConverting.Accept(phrase, mode: TranslationMode.Relaxed);

        Assert.That(result.Warnings.Where(warning => warning.Kind == ParseWarningKind.Adjusted).Select(warning => warning.Message),
            Has.Exactly(1).Contains(" past ").And.Exactly(1).Items);
    }

    /// <summary>
    /// The reason for the rule, in the engine: the hours after midnight are those of Monday, and nothing runs on Tuesday
    /// </summary>
    [Test]
    public void Cron_RunsTheHoursOfOneDate()
    {
        var runs = new HangfireEngine().Next("0 22-6 * * 1", DateTimeZone.Utc, UnixConverting.Now, 18);

        Assert.That(runs.Select(run => run.DayOfWeek), Is.All.EqualTo(IsoDayOfWeek.Monday));
        Assert.That(runs.Take(9).Select(run => run.Hour), Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5, 6, 22, 23 }));
    }

    [TestCase("Hangfire", "0 22-6 * * 1", "every monday at hours 0-6,22,23")]
    [TestCase("Quartz", "0 0 22-6 ? * MON", "every monday at hours 0-6,22,23")]
    [TestCase("Quartz", "0 0 22-6 L * ?", "every month on the last day at hours 0-6,22,23")]
    [TestCase("Hangfire", "45-15 9 * * *", "every day at hours 9 at minutes 0-15,45-59")]
    [TestCase("Hangfire", "0 9 28-3 2 *", "on the 1-3,28,29 at 9am in february")]
    [TestCase("Hangfire", "0 9 25-5 */3 *", "every 3 months on the 1-5,25-31 at 9am")]
    [TestCase("Hangfire", "0 22-6 * * *", "every day between hours 10pm and 6am")]
    [TestCase("Hangfire", "45-15 * * * *", "every hour between minutes 45 and 15")]
    [TestCase("Hangfire", "0 9 25-5 * *", "every day between the 25th and 5th at 9am")]
    public void CronToText_UsesTheWindowOnlyWhereItIsTrue(string scheduler, string cron, string text) => Assert.That(
        Describing.Accept(cron, scheduler == "Quartz" ? CronDialect.Quartz : CronDialect.Hangfire).Value,
        Is.EqualTo(text));
}
