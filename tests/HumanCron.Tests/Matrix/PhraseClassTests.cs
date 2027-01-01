using HumanCron.Cron;
using HumanCron.Models;
using HumanCron.Parsing;
using HumanCron.Tests.Converters;
using HumanCron.Tests.Cron;
using Quartz;

namespace HumanCron.Tests.Matrix;

/// <summary>
/// A few phrases for each class that the other matrix tests do not have: windows of one moment, intervals that are too
/// long, clauses that do not fit together and clauses given twice. Every answer is written down. The time is Tuesday,
/// January 5, 2027, 12:00 UTC.
/// </summary>
[TestFixture]
public class PhraseClassTests
{
    /// <summary>Phrase, then the text for Unix cron, NCrontab, Hangfire and Quartz</summary>
    // A window of one moment
    [TestCase("every 5 minutes between 9am and 9am", "0 9 * * *", "0 0 9 * * *", "0 9 * * *", "0 0 9 * * ?")]
    [TestCase("every hour between 9am and 9am at minutes 15,30", "15,30 9 * * *", "0 15,30 9 * * *", "15,30 9 * * *", "0 15,30 9 * * ?")]
    // A window that would run on after its end
    [TestCase("every 30 minutes between 9am and 5pm", "*/30 9-16 * * *", "0 */30 9-16 * * *", "*/30 9-16 * * *", "0 */30 9-16 * * ?")]
    [TestCase("every 30 seconds between 9am and 5pm", "* 9-16 * * *", "*/30 * 9-16 * * *", "*/30 * 9-16 * * *", "*/30 * 9-16 * * ?")]
    // An interval that is longer than the steps between the named times
    [TestCase("every 120 seconds at minutes 0,30", "0,30 * * * *", "0 0,30 * * * *", "0,30 * * * *", "0 0,30 * * * ?")]
    [TestCase("every 90 minutes at hours 9,17", "0 9,17 * * *", "0 0 9,17 * * *", "0 9,17 * * *", "0 0 9,17 * * ?")]
    // Days or weeks together with a weekday
    [TestCase("every 3 days on monday", "0 0 1,22 * *", "0 0 0 */3 * 1", "0 0 */3 * 1", "0 0 0 ? * MON")]
    [TestCase("every 10 days on monday", "0 0 1 */2 *", "0 0 0 */10 * 1", "0 0 */10 * 1", "FREQ=WEEKLY;INTERVAL=2;BYDAY=MO;BYHOUR=0;BYMINUTE=0;BYSECOND=0")]
    [TestCase("every 5 weeks on monday", "0 0 1 * *", "0 0 0 1-7 * 1", "0 0 * * 1#1", "FREQ=WEEKLY;INTERVAL=5;BYDAY=MO;BYHOUR=0;BYMINUTE=0;BYSECOND=0")]
    // Special days, with and without an interval that has to be counted
    [TestCase("every 2 months on weekday nearest the 10th", "0 0 10 */2 *", "0 0 0 10 */2 *", "0 0 10W */2 *", "0 0 0 10W */2 ?")]
    [TestCase(
        "every 2 years on last weekday in january,june", "0 0 28 1,6 *", "0 0 0 28 1,6 *", "0 0 LW 1,6 *",
        "FREQ=YEARLY;INTERVAL=2;BYMONTH=1,6;BYMONTHDAY=-1;BYHOUR=0;BYMINUTE=0;BYSECOND=0")]
    // Longer than Quartz plans ahead. 1000 weeks are 19.2 years.
    [TestCase("every 200 years on april 10", "0 0 10 4 *", "0 0 0 10 4 *", "0 0 10 4 *", "FREQ=YEARLY;INTERVAL=100;BYMONTH=4;BYMONTHDAY=10;BYHOUR=0;BYMINUTE=0;BYSECOND=0")]
    [TestCase("every 1000 weeks in january", "0 0 1 1 *", "0 0 0 1 1 *", "0 0 1 1 *", "FREQ=YEARLY;INTERVAL=19;BYMONTH=1;BYMONTHDAY=1;BYHOUR=0;BYMINUTE=0;BYSECOND=0")]
    public void Relaxed_RunsTheClosest(string phrase, params string[] expected) => Assert.That(
        EveryScheduler.Names.Select(scheduler => EveryScheduler.Accept(phrase, scheduler, TranslationMode.Relaxed).Value), Is.EqualTo(expected));

    [TestCase("every 90 seconds", "*/2 * * * *", "0 */2 * * * *", "*/2 * * * *")]
    [TestCase("every 7 seconds", "* * * * *", "*/7 * * * * *", "*/7 * * * * *")]
    [TestCase("every 50 hours", "0 0 */2 * *", "0 0 0 */2 * *", "0 0 */2 * *")]
    public void UnevenInterval_RelaxesInCronAndStaysExactInQuartz(string phrase, string unix, string nCrontab, string hangfire) => Assert.Multiple(() =>
    {
        Assert.That(EveryScheduler.Accept(phrase, "Unix cron", TranslationMode.Relaxed).Value, Is.EqualTo(unix));
        Assert.That(EveryScheduler.Accept(phrase, "NCrontab", TranslationMode.Relaxed).Value, Is.EqualTo(nCrontab));
        Assert.That(EveryScheduler.Accept(phrase, "Hangfire", TranslationMode.Relaxed).Value, Is.EqualTo(hangfire));
        Assert.That(QuartzConverting.Accept(phrase).Value.Build(), Is.InstanceOf<ICalendarIntervalTrigger>());
        Assert.That(QuartzConverting.Accept(phrase).Warnings, Is.Empty);
    });

    // A window that would run on after its end
    [TestCase("every 5 minutes between 9am and 9am", "Hangfire", "Hangfire would also run at 9:05am, because it can only stop at the end of an hour.")]
    [TestCase(
        "every 30 seconds between 9am and 5pm", "Hangfire",
        "Hangfire would also run at 5:00:30pm, because it can only stop at the end of an hour. To leave out the last hour, use \"every 30 seconds between hours 9 and 16\".")]
    [TestCase(
        "every hour between 9am and 5pm at minutes 0,30", "Unix cron",
        "Unix cron would also run at 5:30pm, because it can only stop at the end of an hour. To leave out the last hour, use \"every hour between hours 9 and 16 at minutes 0,30\".")]
    // Weeks
    [TestCase("every 2 weeks", "Unix cron", "Unix cron cannot run something every 2 weeks, because it cannot skip weeks. The closest it can run is \"every month on the 1st and 15th\".")]
    [TestCase("every 6 weeks", "Unix cron", "Unix cron cannot run something every 6 weeks, because it cannot skip weeks. The closest it can run is \"every month\".")]
    [TestCase("every 5 weeks on monday", "Unix cron", "Unix cron cannot run something every 5 weeks, because it cannot skip weeks.")]
    [TestCase("every 5 weeks on monday", "Hangfire", "Hangfire cannot run something every 5 weeks, because it cannot skip weeks. The closest it can run is \"every month on 1st monday\".")]
    [TestCase("every 5 weeks on monday,friday", "Hangfire", "Hangfire cannot run something every 5 weeks, because it cannot skip weeks.")]
    // Longer than Quartz plans ahead
    [TestCase("every 200 years on april 10", "Quartz", "Quartz plans about 100 years ahead, so \"every 200 years on april 10th\" would run only once.")]
    public void Strict_Refuses(string phrase, string scheduler, string message) => Assert.That(EveryScheduler.Refuse(phrase, scheduler), Is.EqualTo(message));

    /// <summary>A window may end on the hour when nothing runs after it</summary>
    [Test]
    public void WindowThatEndsOnItsLastRun_IsExact() =>
        Assert.That(UnixConverting.Accept("every hour between 9am and 5pm at minutes 0").Value, Is.EqualTo("0 9-17 * * *"));

    [TestCase("every monday on friday", "\"on friday\" gives the day of the week a second time. A schedule can have only one.")]
    [TestCase("every day on the 1st on the 2nd", "\"on the 2nd\" gives the day a second time. A schedule can have only one.")]
    [TestCase("every day in january in february", "\"in february\" gives the month a second time. A schedule can have only one.")]
    [TestCase("every day in year 2027 in year 2028", "\"in year 2028\" gives the year a second time. A schedule can have only one.")]
    [TestCase("every day at hours 9 at hours 10", "\"at hours 10\" gives the hours a second time. A schedule can have only one.")]
    [TestCase("every hour at minutes 5 at minutes 10", "\"at minutes 10\" gives the minutes a second time. A schedule can have only one.")]
    [TestCase("every day at 9am at 5pm", "\"at 5pm\" gives the time a second time. A schedule can have only one. Try \"every day at hours 9,17\".")]
    public void ClauseGivenTwice_IsNotUnderstood(string phrase, string message) =>
        Assert.That(UnixConverting.Refuse(phrase, reason: ParseErrorReason.NotUnderstood), Is.EqualTo(message));

    [TestCase("0-58 9 * * *", "every day at hours 9 between minutes 0 and 58")]
    [TestCase("0-59 9,17 * * *", "every minute at hours 9,17")]
    [TestCase("5-59 9,17 * * 1", "every monday at hours 9,17 between minutes 5 and 59")]
    [TestCase("10-50/20 9,17 * * *", "every 20 minutes between 10 and 50 of each hour at hours 9,17")]
    [TestCase("*/15 * 28-31 2 *", "every 15 minutes between the 28th and 31st in february")]
    // February has no 30th
    [TestCase("0 9 1,2,30,31 2 *", "on the 1st and 2nd at 9am in february")]
    public void Cron_HasAPhrase(string cron, string phrase) => Assert.That(Describing.Accept(cron, CronDialect.Unix).Value, Is.EqualTo(phrase));

    [TestCase("BYMONTHDAY=-3", "every 5 months on the 3rd to last day at 9am")]
    [TestCase("BYDAY=+3FR", "every 5 months on the 3rd friday at 9am")]
    public void QuartzRule_HasAPhrase(string days, string phrase)
    {
        var result = Explain(days);

        Assert.That(result, Is.TypeOf<ParseResult<string>.Success>(), $"{result}");
        Assert.That(((ParseResult<string>.Success)result).Value, Is.EqualTo(phrase));
    }

    [TestCase(
        "BYMONTHDAY=15,-1",
        "No HumanCron phrase says exactly this schedule. It runs every 5 months on the 15th and the last day of the month at 9am. The next run is on January 15, 2027 at 9am (UTC).")]
    [TestCase("BYDAY=-2FR", "HumanCron cannot say when this recurrence rule runs, because it has no words for the days that it chooses.")]
    [TestCase("BYMONTHDAY=-5,-1", "HumanCron cannot say when this recurrence rule runs, because it has no words for the days that it chooses.")]
    public void QuartzRule_WithoutAPhrase_SaysSo(string days, string message)
    {
        var result = Explain(days);

        Assert.That(result, Is.TypeOf<ParseResult<string>.Error>(), $"{result}");
        Assert.That(((ParseResult<string>.Error)result).Message, Is.EqualTo(message));
    }

    private static ParseResult<string> Explain(string days) => QuartzConverting.Converter().ToNaturalLanguage(
        TriggerBuilder.Create()
            .WithSchedule(RecurrenceScheduleBuilder.Create($"FREQ=MONTHLY;INTERVAL=5;{days};BYHOUR=9;BYMINUTE=0;BYSECOND=0").InTimeZone(TimeZoneInfo.Utc))
            .StartAt(new DateTimeOffset(2027, 1, 8, 9, 0, 0, TimeSpan.Zero))
            .Build());
}
