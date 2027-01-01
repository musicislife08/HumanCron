using HumanCron.Cron;
using HumanCron.Cron.Days;
using HumanCron.Models;
using HumanCron.Tests.Engines;
using NodaTime;

namespace HumanCron.Tests.Cron;

[TestFixture]
public class ScheduleRelaxerTests
{
    /// <summary>
    /// Phrase, Unix cron, NCrontab cron without its leading "0 ", Hangfire cron. Every one is a change on every target.
    /// </summary>
    private static readonly string[][] Changed =
    [
        // Days that some months do not have
        ["every month on 31 at 9am", "0 9 28 * *", "0 9 28 * *", "0 9 L * *"],
        ["every month on 30 at 9am", "0 9 28 * *", "0 9 28 * *", "0 9 L * *"],
        ["every month on 29 at 9am", "0 9 28 * *", "0 9 28 * *", "0 9 L * *"],
        ["every month on the 15th and 31st at 9am", "0 9 15,28 * *", "0 9 15,28 * *", "0 9 15,28 * *"],
        ["every year on february 29", "0 0 28 2 *", "0 0 28 2 *", "0 0 L 2 *"],
        ["every year on february 30", "0 0 28 2 *", "0 0 28 2 *", "0 0 L 2 *"],

        // Intervals
        ["every 2 days", "0 0 */2 * *", "0 0 */2 * *", "0 0 */2 * *"],
        ["every 7 days", "0 0 * * 0", "0 0 * * 0", "0 0 * * 0"],
        ["every 168 hours", "0 0 * * 0", "0 0 * * 0", "0 0 * * 0"],
        ["every 14 days", "0 0 1,15 * *", "0 0 1,15 * *", "0 0 1,15 * *"],
        ["every 21 days", "0 0 1,22 * *", "0 0 1,22 * *", "0 0 1,22 * *"],
        ["every 30 days", "0 0 1 * *", "0 0 1 * *", "0 0 1 * *"],
        ["every 45 days", "0 0 1 */2 *", "0 0 1 */2 *", "0 0 1 */2 *"],
        ["every 36 hours", "0 0 */2 * *", "0 0 */2 * *", "0 0 */2 * *"],
        ["every 45 minutes", "*/45 * * * *", "*/45 * * * *", "*/45 * * * *"],
        ["every 59 minutes", "0 * * * *", "0 * * * *", "0 * * * *"],
        ["every 90 minutes", "0 */2 * * *", "0 */2 * * *", "0 */2 * * *"],
        ["every 90 minutes at 9:10am", "10 1,3,5,7,9,11,13,15,17,19,21,23 * * *", "10 1,3,5,7,9,11,13,15,17,19,21,23 * * *", "10 1,3,5,7,9,11,13,15,17,19,21,23 * * *"],
        ["every 90 minutes between 9am and 5pm", "0 9-17/2 * * *", "0 9-17/2 * * *", "0 9-17/2 * * *"],
        ["every 45 minutes on monday in january", "*/45 * * 1 1", "*/45 * * 1 1", "*/45 * * 1 1"],
        ["every 5 months", "0 0 1 */5 *", "0 0 1 */5 *", "0 0 1 */5 *"],
        ["every 10 months", "0 0 1 1 *", "0 0 1 1 *", "0 0 1 1 *"],
        ["every 2 weeks", "0 0 1,15 * *", "0 0 1,15 * *", "0 0 1,15 * *"],
        ["every 3 weeks", "0 0 1,22 * *", "0 0 1,22 * *", "0 0 1,22 * *"],
        ["every 4 weeks", "0 0 1 * *", "0 0 1 * *", "0 0 1 * *"],
        ["every 2 weeks on monday at 9am", "0 9 1,15 * *", "0 9 1-7,15-21 * 1", "0 9 1-7,15-21 * 1"],
        ["every 3 weeks on monday at 9am", "0 9 1,22 * *", "0 9 1-7,22-28 * 1", "0 9 1-7,22-28 * 1"],
        ["every 4 weeks on monday at 9am", "0 9 1 * *", "0 9 1-7 * 1", "0 9 * * 1#1"],
        ["every 2 years on april 10 at 9am", "0 9 10 4 *", "0 9 10 4 *", "0 9 10 4 *"],
        ["every year on april 10 at 9am in year 2027", "0 9 10 4 *", "0 9 10 4 *", "0 9 10 4 *"],

        // Phrases that leave something open, or say it twice
        ["every month on monday at 9am", "0 9 1 * *", "0 9 1-7 * 1", "0 9 * * 1#1"],
        ["every month on weekdays at 9am", "0 9 1 * *", "0 9 1 * *", "0 9 1W * *"],
        ["every year on monday", "0 0 1 1 *", "0 0 1-7 1 1", "0 0 * 1 1#1"],
        ["every month in january", "0 0 1 1 *", "0 0 1 1 *", "0 0 1 1 *"],
        ["every 3 months on april 10", "0 0 10 4 *", "0 0 10 4 *", "0 0 10 4 *"],
        ["every month on 15 on monday", "0 0 15 * *", "0 0 15 * *", "0 0 15 * *"],
        ["every 30 minutes between 9am and 5pm", "*/30 9-16 * * *", "*/30 9-16 * * *", "*/30 9-16 * * *"],
    ];

    /// <summary>
    /// The same columns. Null where strict mode runs the phrase exactly, so that nothing may change.
    /// </summary>
    private static readonly string?[][] ChangedOnSome =
    [
        ["every month on 3rd friday at 9am", "0 9 15 * *", null, null],
        ["every month on 1st friday at 9am", "0 9 1 * *", null, null],
        ["every month on 5th friday at 9am", "0 9 28 * *", null, null],
        ["every month on last monday at 9am", "0 9 28 * *", "0 9 22-28 * 1", null],
        ["every month on last day at 9am", "0 9 28 * *", "0 9 28 * *", null],
        ["every month on 3rd to last day at 9am", "0 9 26 * *", "0 9 26 * *", null],
        ["every month on weekday nearest the 15th at 9am", "0 9 15 * *", "0 9 15 * *", null],
    ];

    private static IEnumerable<TestCaseData> Rows()
    {
        foreach (var row in Changed.Concat(ChangedOnSome))
        {
            yield return new TestCaseData(row[0], "Unix", row[1]);
            yield return new TestCaseData(row[0], "NCrontab", row[2] is { } cron ? $"0 {cron}" : null);
            yield return new TestCaseData(row[0], "Hangfire", row[3]);
        }

        yield return new TestCaseData("every 30 seconds", "Unix", "* * * * *");
        yield return new TestCaseData("every 100 seconds at hours 9,17", "Unix", "*/2 9,17 * * *");
        yield return new TestCaseData("every 30 seconds", "NCrontab", null);
        yield return new TestCaseData("every 30 seconds", "Hangfire", null);
    }

    private static CronDialect Dialect(string name) => name switch
    {
        "Unix" => CronDialect.Unix,
        "NCrontab" => CronDialect.NCrontab,
        "Hangfire" => CronDialect.Hangfire,
        _ => CronDialect.Quartz
    };

    [TestCaseSource(nameof(Rows))]
    public void RunsTheClosestSchedule(string phrase, string target, string? cron)
    {
        var dialect = Dialect(target);
        var warnings = Relaxing.Relax(phrase, dialect).Warnings;
        if (cron is null)
        {
            Assert.That(Relaxing.Cron(phrase, dialect), Is.EqualTo(Relaxing.Render(Compiling.Accept(phrase), dialect, phrase)));
            Assert.That(warnings, Is.Empty);
            return;
        }

        Assert.That(Relaxing.Cron(phrase, dialect), Is.EqualTo(cron));
        Assert.That(warnings, Has.Count.EqualTo(1));
        Assert.That(warnings[0].Kind, Is.EqualTo(ParseWarningKind.Adjusted));
        Assert.That(warnings[0].Message, Does.Contain(dialect.Name).And.Contain(" This runs "));
    }

    [TestCase("every year on last day", "0 0 31 12 *", "0 0 L 12 *")]
    [TestCase("every 12 months on last day", "0 0 31 12 *", "0 0 L 12 *")]
    [TestCase("every 10 months on last day", "0 0 31 12 *", "0 0 L 12 *")]
    [TestCase("every year on last weekday", "0 0 28 12 *", "0 0 LW 12 *")]
    public void LastDayOfTheYear_IsInDecember(string phrase, string unix, string hangfire)
    {
        Assert.That(Relaxing.Cron(phrase, CronDialect.Unix), Is.EqualTo(unix));
        Assert.That(Relaxing.Cron(phrase, CronDialect.Hangfire), Is.EqualTo(hangfire));
    }

    /// <summary>
    /// February never has 30 days, and its first day is the closest to the 30th to last
    /// </summary>
    [Test]
    public void DayCountedBackBeyondTheMonth_IsTheFirst()
    {
        Assert.That(Relaxing.Cron("every month on 30th to last day in february", CronDialect.Unix), Is.EqualTo("0 0 1 2 *"));
        Assert.That(Relaxing.Cron("every month on 30th to last day in february", CronDialect.Hangfire), Is.EqualTo("0 0 1 2 *"));
    }

    /// <summary>
    /// The days of the range stay and the weekday goes, about as often as the weekday occurs there
    /// </summary>
    [TestCase("every weekday between the 1st and 15th", "0 0 1-15 * *")]
    [TestCase("every monday between the 1st and 7th", "0 0 1 * *")]
    [TestCase("every 7 days on monday between the 1st and 7th", "0 0 1 * *")]
    [TestCase("every 2 weeks between the 1st and 7th", "0 0 1 */2 *")]
    [TestCase("every 2 weeks between the 1st and 31st", "0 0 1-15/14 * *")]
    public void RangeOfDays_Stays(string phrase, string cron)
    {
        Assert.That(Relaxing.Cron(phrase, CronDialect.Unix), Is.EqualTo(cron));
        Assert.That(Relaxing.Cron(phrase, CronDialect.Hangfire), Is.EqualTo(cron));
    }

    /// <summary>
    /// The result is exact, so there is nothing to warn about, although strict mode asks for other words
    /// </summary>
    [TestCase("every 7 days on monday", "0 0 * * 1")]
    [TestCase("every month on last day in january", "0 0 31 1 *")]
    [TestCase("every year on january 31", "0 0 31 1 *")]
    [TestCase("every month between the 1st and 31st", "0 0 1-31 * *")]
    [TestCase("every 2 days between the 1st and 31st", "0 0 1-31/2 * *")]
    public void ExactResult_HasNoWarning(string phrase, string cron)
    {
        Assert.That(Relaxing.Cron(phrase, CronDialect.Unix), Is.EqualTo(cron));
        Assert.That(Relaxing.Messages(phrase, CronDialect.Unix), Is.Empty);
    }

    [Test]
    public void DayInAMonthThatMissesItInSomeYears_StillRunsEveryYear()
    {
        Assert.That(Relaxing.Cron("every year on 5th monday in january", CronDialect.Hangfire), Is.EqualTo("0 0 * 1 1L"));
        Assert.That(Relaxing.Cron("every year on 5th monday in january", CronDialect.NCrontab), Is.EqualTo("0 0 0 22-28 1 1"));
    }

    [Test]
    public void SkippedDatesWarning_StaysOnlyWhileDatesAreSkipped()
    {
        Assert.That(SkippedDateDetector.Detect(Relaxing.Relax("every month on 5th monday", CronDialect.NCrontab).Schedule, CronDialect.NCrontab), Is.Not.Null);
        Assert.That(SkippedDateDetector.Detect(Relaxing.Relax("every month on 31", CronDialect.NCrontab).Schedule, CronDialect.NCrontab), Is.Null);
        Assert.That(SkippedDateDetector.Detect(Relaxing.Relax("every month on 31", CronDialect.Hangfire).Schedule, CronDialect.Hangfire), Is.Null);
    }

    [Test]
    public void QuartzCombinesTheLastDayWithOtherDays()
    {
        Assert.That(Relaxing.Cron("every month on the 15th and 31st at 9am", CronDialect.Quartz), Is.EqualTo("0 0 9 15,L * ?"));
        Assert.That(
            new QuartzEngine().Next("0 0 9 15,L * ?", DateTimeZone.Utc, Instant.FromUtc(2027, 2, 1, 0, 0), 3),
            Is.EqualTo(new[] { new LocalDateTime(2027, 2, 15, 9, 0), new LocalDateTime(2027, 2, 28, 9, 0), new LocalDateTime(2027, 3, 15, 9, 0) }));
        Assert.That(
            new DaysAndLastDay([15]).DaysIn(2027, 2), Is.EqualTo(new[] { 15, 28 }));
    }

    [Test]
    public void EachChange_HasItsOwnWarning()
    {
        Assert.That(Relaxing.Cron("every 5 months on 31 at 9am", CronDialect.Hangfire), Is.EqualTo("0 9 L */5 *"));
        Assert.That(Relaxing.Messages("every 5 months on 31 at 9am", CronDialect.Hangfire), Is.EqualTo(new[]
        {
            "Hangfire cannot run every 5 months, because it starts counting again each year. This runs every year on the last day of January, June and November at 9am.",
            "Hangfire would skip the months without a 31st. This runs every year on the last day of January, June and November at 9am."
        }));
    }

    /// <summary>
    /// The texts that a user sees, with one of each kind of change and of each form of schedule
    /// </summary>
    [TestCase("every 2 days at 9am", "Unix", "Unix cron cannot run every 2 days, because it starts counting again each month. This runs every 2 days at 9am, starting again on the 1st of each month.")]
    [TestCase("every 7 days", "Unix", "Unix cron can run every 7 days only on a fixed weekday, and none is named. This runs every Sunday.")]
    [TestCase("every 30 seconds on monday", "Unix", "Unix cron cannot run \"every 30 seconds on monday\", because it can only start a job on the full minute. This runs every minute, every Monday.")]
    [TestCase("every 45 minutes", "Hangfire", "Hangfire cannot run every 45 minutes, because it starts counting again each hour. This runs at minutes 0 and 45 of every hour.")]
    [TestCase("every 90 minutes at hours 9,17", "NCrontab", "NCrontab cannot run \"every 90 minutes at hours 9,17\", because it starts counting again each hour. This runs every day at 9am and 5pm.")]
    [TestCase("every 2 weeks on monday at 9am", "NCrontab", "NCrontab cannot run \"every 2 weeks on monday\", because it cannot skip weeks. This runs on the 1st and 3rd Monday of every month at 9am.")]
    [TestCase("every 30 minutes between 9am and 5pm", "Unix", "Unix cron cannot stop at 5pm, because it can only stop at the end of an hour. This runs every 30 minutes from 9am to 4:30pm.")]
    [TestCase("every month on 15 on monday", "Hangfire", "\"on the 15th\" and \"on monday\" both say which day to run, so only \"on the 15th\" is used for Hangfire. This runs on the 15th of every month.")]
    [TestCase("every month on monday", "Hangfire", "\"every month on monday\" does not say which one, so the first is used for Hangfire. This runs on the 1st Monday of every month.")]
    [TestCase("every month on monday", "Unix", "\"every month on monday\" does not say which one, and Unix cron cannot pick one. This runs on the 1st of every month.")]
    [TestCase("every month on weekdays", "Hangfire", "\"every month on weekdays\" does not say which one, so the first is used for Hangfire. This runs on the first day from Monday to Friday of every month.")]
    [TestCase("every month in january", "Unix", "\"every month in january\" does not say which day, so the 1st is used for Unix cron. This runs every year on January 1.")]
    [TestCase("every 3 months on april 10", "Unix", "\"every 3 months\" and \"in april\" both say which months to run in, so only \"in april\" is used for Unix cron. This runs every year on April 10.")]
    [TestCase("every year on last day", "Hangfire", "\"every year on last day\" does not say which month, so December is used for Hangfire. This runs every year on the last day of December.")]
    [TestCase("every hour at 9am at minutes 0,30", "Unix", "\"every hour\" and \"at 9am\" do not say whether to run only in that hour, so \"at 9am\" is not used for Unix cron. This runs every 30 minutes.")]
    [TestCase("every month on last day", "Unix", "Unix cron cannot run on the last day of the month. This runs on the 28th of every month.")]
    [TestCase("every month on 31", "Unix", "Unix cron would skip the months without a 31st. This runs on the 28th of every month.")]
    [TestCase("every year on february 29", "Hangfire", "Hangfire would skip the years without a 29th in February. This runs every year on the last day of February.")]
    [TestCase("every year on february 30", "Unix", "There is no 30th in February, so Unix cron would never run then. This runs every year on February 28.")]
    [TestCase("every day at midnight in year 2027", "Unix", "Unix cron cannot run only in the year 2027. This runs every day at 12am.")]
    public void Message(string phrase, string target, string message) =>
        Assert.That(Relaxing.Messages(phrase, Dialect(target)), Is.EqualTo(new[] { message }));

    /// <summary>
    /// On one day alone, 10pm to 6am is the night before and the night after
    /// </summary>
    [TestCase("every 30 minutes between 10pm and 6am", "every 30 minutes from 10pm to 5:30am")]
    [TestCase("every 30 minutes between 10pm and 6am on monday", "every 30 minutes from 12am to 5:30am and from 10pm to 11:30pm, every Monday")]
    public void WindowAcrossMidnight_IsDescribedAsItRuns(string phrase, string runs) =>
        Assert.That(Relaxing.Messages(phrase, CronDialect.Unix).Single(), Does.EndWith($" This runs {runs}."));

    [Test]
    public void ExactMessage() => Assert.That(
        Relaxing.Messages("every 2 years on april 10", CronDialect.Unix),
        Is.EqualTo(new[] { "Unix cron cannot run every 2 years. This runs every year on April 10." }));
}
