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
        var warnings = Relaxing.Relax(phrase, dialect).Warnings();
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
    /// A weekday with a range of days is those weekdays among those days. Unix cannot combine them and runs about as often.
    /// </summary>
    [TestCase("every monday between the 1st and 7th", "0 0 1 * *", "0 0 1-7 * 1")]
    [TestCase("every month on monday between the 1st and 7th", "0 0 1 * *", "0 0 1-7 * 1")]
    [TestCase("every 7 days on monday between the 1st and 7th", "0 0 1 * *", "0 0 1-7 * 1")]
    [TestCase("every weekday between the 1st and 15th", "0 0 1-5,8-12,15 * *", "0 0 1-15 * 1-5")]
    [TestCase("every hour on monday between the 10th and 12th", "0 * 10 1,3,5,7,9,11 *", "0 * 10-12 * 1")]
    [TestCase("every 30 minutes on monday between the 30th and 31st", "*/30 * 30 1,5,9 *", "*/30 * 30,31 * 1")]
    [TestCase("every 2 hours on monday between the 10th and 12th", "0 */2 10 1,3,5,7,9,11 *", "0 */2 10-12 * 1")]
    [TestCase("every 45 minutes on monday between the 10th and 12th", "*/45 * 10 1,3,5,7,9,11 *", "*/45 * 10-12 * 1")]
    [TestCase("every 2 months on monday between the 10th and 12th", "0 0 10 */2 *", "0 0 10-12 */2 1")]
    [TestCase("every 2 days on monday between the 30th and 31st", "0 0 30 1,5,9 *", "0 0 30,31 * 1")]
    [TestCase("every 2 days on monday between the 1st and 7th", "0 0 1 1,3,5,7,9,11 *", "0 0 1-7/2 * 1")]
    [TestCase("every 3 days on monday,friday between the 1st and 7th", "0 0 1 * *", "0 0 1-7/3 * 1,5")]
    [TestCase("every 3 days on weekdays between the 1st and 31st", "0 0 */4 * *", "0 0 1-31/3 * 1-5")]
    public void WeekdayWithARangeOfDays_IsBoth(string phrase, string unix, string both) => AssertCron(phrase, unix, both);

    /// <summary>
    /// The interval is relaxed first, and then runs inside the range at least once in each of its months
    /// </summary>
    [TestCase("every week between the 1st and 15th", "0 0 1,8 * *", "0 0 1,8 * *")]
    [TestCase("every 2 weeks between the 1st and 7th", "0 0 1 * *", "0 0 1 * *")]
    [TestCase("every 2 weeks between the 1st and 31st", "0 0 1,15 * *", "0 0 1,15 * *")]
    [TestCase("every 4 weeks between the 1st and 7th", "0 0 1 * *", "0 0 1 * *")]
    [TestCase("every 4 weeks between the 10th and 12th", "0 0 10 * *", "0 0 10 * *")]
    [TestCase("every 8 weeks between the 10th and 20th", "0 0 10 */2 *", "0 0 10 */2 *")]
    [TestCase("every 4 weeks on monday between the 1st and 7th", "0 0 1 * *", "0 0 1-7 * 1")]
    [TestCase("every 4 weeks on monday between the 25th and 5th", "0 0 25 * *", "0 0 1-3,25-28 * 1")]
    [TestCase("every 2 weeks on monday between the 1st and 31st", "0 0 1,15 * *", "0 0 1-7,15-21 * 1")]
    public void WeeksWithARangeOfDays_RunInsideIt(string phrase, string unix, string both) => AssertCron(phrase, unix, both);

    [TestCase("4 weeks", "28 days", "")]
    [TestCase("4 weeks", "28 days", " between the 1st and 7th")]
    [TestCase("4 weeks", "28 days", " on monday between the 1st and 7th")]
    [TestCase("2 weeks", "14 days", " between the 1st and 7th")]
    [TestCase("2 weeks", "14 days", " on monday,friday")]
    [TestCase("2 weeks", "336 hours", " on monday")]
    [TestCase("week", "7 days", " between the 1st and 7th")]
    [TestCase("week", "168 hours", " on monday between the 1st and 15th")]
    public void EqualIntervals_RunTheSame(string weeks, string other, string rest)
    {
        foreach (var dialect in new[] { CronDialect.Unix, CronDialect.NCrontab, CronDialect.Hangfire })
        {
            Assert.That(Relaxing.Cron($"every {other}{rest}", dialect), Is.EqualTo(Relaxing.Cron($"every {weeks}{rest}", dialect)), dialect.Name);
        }
    }

    /// <summary>
    /// The interval is relaxed first, and the weekday stays where the target can combine it with dates
    /// </summary>
    [TestCase("every 2 days on weekdays", "0 0 */3 * *", "0 0 */2 * 1-5")]
    [TestCase("every 3 days on weekdays", "0 0 */4 * *", "0 0 */3 * 1-5")]
    [TestCase("every 4 days on weekdays", "0 0 */6 * *", "0 0 */4 * 1-5")]
    [TestCase("every 36 hours on weekdays", "0 0 */2 * *", "0 0 */2 * 1-5")]
    [TestCase("every 2 days on monday,wednesday,friday", "0 0 */5 * *", "0 0 */2 * 1,3,5")]
    [TestCase("every 2 days on monday", "0 0 1,15 * *", "0 0 */2 * 1")]
    [TestCase("every 30 days on monday", "0 0 1 * *", "0 0 * * 1#1")]
    [TestCase("every 45 days on monday", "0 0 1 */2 *", "0 0 * */2 1#1")]
    public void UnevenDaysWithWeekdays_KeepTheWeekdays(string phrase, string unix, string hangfire) => AssertCron(phrase, unix, hangfire);

    private static void AssertCron(string phrase, string unix, string hangfire)
    {
        Assert.That(Relaxing.Cron(phrase, CronDialect.Unix), Is.EqualTo(unix));
        Assert.That(Relaxing.Cron(phrase, CronDialect.Hangfire), Is.EqualTo(hangfire));
        if (!hangfire.Contains('#'))
        {
            Assert.That(Relaxing.Cron(phrase, CronDialect.NCrontab), Is.EqualTo($"0 {hangfire}"));
        }
    }

    /// <summary>
    /// Everything that is lost is named, also when several things are
    /// </summary>
    [TestCase("every month on weekday nearest the 31st", "Unix", "31st", "weekday nearest")]
    [TestCase("every month on weekday nearest the 31st", "NCrontab", "31st", "weekday nearest")]
    [TestCase("every year on 5th monday in january", "Unix", "years without", "cannot run on the 5th Monday")]
    [TestCase("every 4 weeks on monday between the 1st and 7th", "Unix", "every 4 weeks", "on monday")]
    [TestCase("every 3 days on weekdays between the 1st and 31st", "Unix", "every 3 days", "on weekdays")]
    [TestCase("every 2 weeks on monday", "Unix", "every 2 weeks", "cannot combine \"on monday\" with dates")]
    public void EveryLoss_IsNamed(string phrase, string target, string first, string second) =>
        Assert.That(string.Join(' ', Relaxing.Messages(phrase, Dialect(target))), Does.Contain(first).And.Contain(second));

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
    /// Only words of the phrase are quoted, not a phrase that an earlier step made of it
    /// </summary>
    [Test]
    public void ChangedPhrase_IsNotQuoted()
    {
        const string runs = "This runs every year on the 1st of January and June.";
        Assert.That(Relaxing.Messages("every 5 months in january,june", CronDialect.Unix), Is.EqualTo(new[]
        {
            $"\"every 5 months\" and \"in january,june\" both say which months to run in, so Unix cron uses only \"in january,june\". {runs}",
            $"\"every 5 months in january,june\" does not say which day, so Unix cron uses the 1st. {runs}"
        }));
    }

    /// <summary>
    /// The sentence about the weekday and the range must be true of what runs in the end
    /// </summary>
    [TestCase("Hangfire", "every monday between the 10th and 12th in january", "but in some years no day in January is both, so Hangfire cannot keep to both.")]
    [TestCase("NCrontab", "every hour on monday between the 10th and 12th in january", "but in some years no day in January is both, so NCrontab cannot keep to both.")]
    [TestCase("Hangfire", "every monday between the 10th and 12th", "so Hangfire runs on the days that are both.")]
    [TestCase("NCrontab", "every monday between the 1st and 7th in january", "so NCrontab runs on the days that are both.")]
    [TestCase("NCrontab", "every 36 hours on monday between the 1st and 7th in january", "so NCrontab runs on the days that are both.")]
    [TestCase("Hangfire", "every 36 hours on monday between the 1st and 7th in january", "so Hangfire runs on the days that are both.")]
    [TestCase("NCrontab", "every 3 days on weekdays between the 10th and 12th in january", "but all days that are both would be too often, so NCrontab uses a date.")]
    [TestCase("Hangfire", "every 3 days on weekdays between the 10th and 12th in january", "but all days that are both would be too often, so Hangfire uses a date.")]
    public void WeekdayAndRange_AreOnlyCalledBothWhenTheyAre(string target, string phrase, string expected) =>
        Assert.That(Relaxing.Messages(phrase, Dialect(target))[0], Does.Contain($" both say which day to run, {expected}"));

    /// <summary>
    /// Skipping days must not lose a weekday that the range has in every year, unless keeping it runs far more often
    /// </summary>
    [TestCase("every 36 hours on monday between the 1st and 7th in january", "0 0 1 1 *", "0 0 1-7 1 1")]
    [TestCase("every 2 days on monday between the 1st and 7th in january", "0 0 1 1 *", "0 0 1-7 1 1")]
    [TestCase("every 3 days on weekdays between the 10th and 12th in january", "0 0 10 1 *", "0 0 10 1 *")]
    public void WeekdayThatTheRangeAlwaysHas_IsKept(string phrase, string unix, string both) => AssertCron(phrase, unix, both);

    /// <summary>
    /// Unix runs on dates instead of the weekday, in as few months as the range has it. Without a weekday it is every month.
    /// </summary>
    [TestCase("every 2 weeks on monday between the 30th and 31st", "0 0 30 1,5,9 *", "0 0 30,31 * 1")]
    [TestCase("every 4 weeks on monday between the 10th and 12th", "0 0 10 1,3,5,7,9,11 *", "0 0 10-12 * 1")]
    [TestCase("every 24 days on monday between the 10th and 12th", "0 0 10 1,3,5,7,9,11 *", "0 0 10-12 * 1")]
    [TestCase("every 2 weeks between the 30th and 31st", "0 0 30 * *", "0 0 30 * *")]
    public void LongIntervalInAShortRange_RunsAsOftenAsTheWeekday(string phrase, string unix, string both) => AssertCron(phrase, unix, both);

    /// <summary>
    /// A range that wraps from the 29th to 31st has dates that some months lack. Every named month still runs, and only inside
    /// the range.
    /// </summary>
    [TestCase("every 36 hours on monday between the 31st and 5th in january,february", "0 0 1 1,2 *", "0 0 1-5,31 1,2 1")]
    [TestCase("every 14 days on monday,friday between the 31st and 2nd in january,april", "0 0 1 1,4 *", "0 0 1 1,4 *")]
    [TestCase("every 14 days on monday,friday between the 31st and 2nd in april", "0 0 1 4 *", "0 0 1 4 *")]
    [TestCase("every 5 days on weekdays between the 25th and 5th in february", "0 0 3,25 2 *", "0 0 1-3,25-28 2 1,2")]
    [TestCase("every 3 days between the 31st and 2nd in april", "0 0 1 4 *", "0 0 1 4 *")]
    [TestCase("every 4 weeks between the 31st and 5th", "0 0 1 * *", "0 0 1 * *")]
    [TestCase("every 2 weeks on weekdays between the 30th and 3rd in february", "0 0 1,2 2 *", "0 0 1-3 2 1-5")]
    public void RangeAcrossTheEndOfAMonth_RunsInEveryNamedMonth(string phrase, string unix, string both) => AssertCron(phrase, unix, both);

    /// <summary>
    /// The interval becomes whole days first, and then steps through the whole range: 36 hours are 2 days, 60 hours are 3
    /// </summary>
    [TestCase("every 36 hours between the 15th and 31st", "0 0 15-31/2 * *")]
    [TestCase("every 36 hours between the 20th and 31st", "0 0 20-31/2 * *")]
    [TestCase("every 60 hours between the 1st and 31st", "0 0 */3 * *")]
    [TestCase("every 36 hours between the 25th and 5th", "0 0 2,4,25,27,29,31 * *")]
    public void HoursInARange_StepLikeWholeDays(string phrase, string cron) => AssertCron(phrase, cron, cron);

    /// <summary>
    /// January 2027 has no Monday from the 1st to the 3rd, so there is no rate to compare with
    /// </summary>
    [Test]
    public void WeekdayThatTheOnlyYearDoesNotHave_IsADate() =>
        Assert.That(
            Relaxing.Cron("every monday between the 1st and 3rd in january in year 2027", CronDialect.Quartz), Is.EqualTo("0 0 0 1 1 ? 2027"));

    /// <summary>
    /// February never has the range, so the last day of the month is outside of it. Both the range and the interval are named.
    /// </summary>
    [Test]
    public void RangeThatNeverOccurs_NamesTheIntervalToo() =>
        Assert.That(
            string.Join(' ', Relaxing.Messages("every 2 days on monday between the 30th and 31st in february", CronDialect.Unix)),
            Does.Contain("cannot run every 2 days").And.Contain("There is no 30th in February"));

    /// <summary>
    /// Dates in place of weekdays run as often as asked, and stay spread over the range
    /// </summary>
    [TestCase("every monday between the 1st and 31st", "0 0 1,8,15,22 * *")]
    [TestCase("every weekday between the 10th and 12th", "0 0 10,11 * *")]
    [TestCase("every 24 days on weekdays between the 10th and 12th", "0 0 10 * *")]
    [TestCase("every 36 hours on monday,friday between the 1st and 31st", "0 0 1,8,15,22 * *")]
    public void DatesInsteadOfWeekdays_RunAsOftenAsAsked(string phrase, string unix) =>
        Assert.That(Relaxing.Cron(phrase, CronDialect.Unix), Is.EqualTo(unix));

    [Test]
    public void EachMonth_IsNotAddedToTheUsersWords() =>
        Assert.That(string.Join(' ', Relaxing.Messages("every 3 days on weekdays between the 1st and 31st", CronDialect.Unix)), Does.Not.Contain("31st of each month"));

    /// <summary>
    /// The texts that a user sees, with one of each kind of change and of each form of schedule
    /// </summary>
    [TestCase("every 2 days at 9am", "Unix", "Unix cron cannot run every 2 days, because it starts counting again each month. This runs every 2 days at 9am, starting again on the 1st of each month.")]
    [TestCase("every 7 days", "Unix", "Unix cron can run every 7 days only on a fixed weekday, and none is named. This runs every Sunday.")]
    [TestCase("every 30 seconds on monday", "Unix", "Unix cron cannot run every 30 seconds on Monday, because it can only start a job on the full minute. This runs every minute, every Monday.")]
    [TestCase("every 45 minutes", "Hangfire", "Hangfire cannot run every 45 minutes, because it starts counting again each hour. This runs at minutes 0 and 45 of every hour.")]
    [TestCase("every 90 minutes at hours 9,17", "NCrontab", "NCrontab cannot run every 90 minutes at hours 9,17, because it starts counting again each hour. This runs every day at 9am and 5pm.")]
    [TestCase("every 2 weeks on monday at 9am", "NCrontab", "NCrontab cannot run every 2 weeks on Monday, because it cannot skip weeks. This runs on the 1st and 3rd Monday of every month at 9am.")]
    [TestCase("every 30 minutes between 9am and 5pm", "Unix", "Unix cron cannot stop at 5pm, because it can only stop at the end of an hour. This runs every 30 minutes from 9am to 4:30pm.")]
    [TestCase("every 90 minutes between 9am and 5pm", "Unix", "Unix cron cannot run every 90 minutes between 9am and 5pm, because it starts counting again each hour. This runs every day at 9am, 11am, 1pm, 3pm and 5pm.")]
    [TestCase("every 45 minutes between hours 9 and 17", "Unix", "Unix cron cannot run every 45 minutes between hours 9 and 17, because it starts counting again each hour. This runs at minutes 0 and 45 of every hour from 9am to 5:45pm.")]
    [TestCase("every 120 minutes at hours 9,17", "Unix", "Unix cron cannot run every 120 minutes at hours 9,17, because it cannot leave out a named hour. This runs every day at 9am and 5pm.")]
    [TestCase("every week between the 1st and 15th", "Unix", "Unix cron cannot run every week between the 1st and 15th, because it counts weeks by their weekday and none is named. This runs on the 1st and 8th of every month.")]
    [TestCase("every 2 weeks on monday", "Unix", "Unix cron cannot run every 2 weeks on Monday, because it cannot skip weeks. It also cannot combine \"on monday\" with dates, so it uses dates only. This runs on the 1st and 15th of every month.")]
    [TestCase("every 10 days on monday in january", "Unix", "Unix cron cannot run every 10 days on Monday in January, because it starts counting again each month. It also cannot combine \"on monday\" with dates, so it uses dates only. This runs every year on January 1.")]
    [TestCase("every 2 days on weekdays at 9am", "Hangfire", "Hangfire cannot run every 2 days on weekdays, because it starts counting again each month. This runs every 2 days at 9am, starting again on the 1st of each month, and only on Monday to Friday.")]
    [TestCase("every monday between the 1st and 7th", "Hangfire", "\"on monday\" and \"between the 1st and 7th\" both say which day to run, so Hangfire runs on the days that are both. This runs every Monday that falls on the 1st to 7th of every month.")]
    [TestCase("every monday between the 1st and 7th", "Unix", "\"on monday\" and \"between the 1st and 7th\" both say which day to run. Unix cron cannot combine them, so it uses dates only. This runs on the 1st of every month.")]
    [TestCase("every month on weekday nearest the 31st", "Unix", "Unix cron would skip the months without a 31st. It also cannot run on the weekday nearest the 31st. This runs on the 28th of every month.")]
    [TestCase("every year on 5th monday in january", "Unix", "Unix cron would skip the years without a 5th Monday in January. It also cannot run on the 5th Monday of the month. This runs every year on January 28.")]
    [TestCase("every 3 months on 5th monday", "Hangfire", "Hangfire would skip the months without a 5th Monday, which can be all of January, April, July and October in some years. This runs every year on the last Monday of January, April, July and October.")]
    [TestCase("every month on 15 on monday", "Hangfire", "\"on the 15th\" and \"on monday\" both say which day to run, so Hangfire uses only \"on the 15th\". This runs on the 15th of every month.")]
    [TestCase("every month on monday", "Hangfire", "\"every month on monday\" does not say which one, so Hangfire uses the first. This runs on the 1st Monday of every month.")]
    [TestCase("every month on monday", "Unix", "\"every month on monday\" does not say which one, and Unix cron cannot pick one. This runs on the 1st of every month.")]
    [TestCase("every month on weekdays", "Hangfire", "\"every month on weekdays\" does not say which one, so Hangfire uses the first. This runs on the first day from Monday to Friday of every month.")]
    [TestCase("every month in january", "Unix", "\"every month in january\" does not say which day, so Unix cron uses the 1st. This runs every year on January 1.")]
    [TestCase("every 3 months on april 10", "Unix", "\"every 3 months\" and \"in april\" both say which months to run in, so Unix cron uses only \"in april\". This runs every year on April 10.")]
    [TestCase("every year on last day", "Hangfire", "\"every year on last day\" does not say which month, so Hangfire uses December. This runs every year on the last day of December.")]
    [TestCase("every hour at 9am at minutes 0,30", "Unix", "\"every hour\" and \"at 9am\" do not say whether to run only in that hour, so Unix cron runs in every hour. This runs every 30 minutes.")]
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
        Assert.That(Relaxing.Messages(phrase, CronDialect.Unix), Is.Not.Empty.And.All.EndsWith($" This runs {runs}."));

    [Test]
    public void ExactMessage() => Assert.That(
        Relaxing.Messages("every 2 years on april 10", CronDialect.Unix),
        Is.EqualTo(new[] { "Unix cron cannot run every 2 years. This runs every year on April 10." }));
}
