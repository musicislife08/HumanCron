using HumanCron.Parsing;
using HumanCron.Tests.Converters;
using HumanCron.Tests.Engines;
using NodaTime;

namespace HumanCron.Tests.Matrix;

/// <summary>
/// When a phrase really runs, a few cases for each class of phrase. The dates are written down from the calendar, so a
/// failure means that HumanCron, a scheduler or the time zone data changed, and not the test. The time is Tuesday,
/// January 5, 2027, just after 12:00 UTC.
/// </summary>
[TestFixture]
public class RunDatesTests
{
    private static readonly Instant Now = Instant.FromUtc(2027, 1, 5, 12, 0, 31);

    // Intervals
    [TestCase("every minute", "2027-01-05 12:01", "2027-01-05 12:02", "2027-01-05 12:03")]
    [TestCase("every 15 minutes", "2027-01-05 12:15", "2027-01-05 12:30", "2027-01-05 12:45", "2027-01-05 13:00")]
    [TestCase("every hour", "2027-01-05 13:00", "2027-01-05 14:00")]
    [TestCase("every 6 hours", "2027-01-05 18:00", "2027-01-06 00:00", "2027-01-06 06:00")]
    [TestCase("every 6 hours at 2pm", "2027-01-05 14:00", "2027-01-05 20:00", "2027-01-06 02:00", "2027-01-06 08:00")]
    [TestCase("every day", "2027-01-06 00:00", "2027-01-07 00:00")]
    [TestCase("every week", "2027-01-10 00:00", "2027-01-17 00:00", "2027-01-24 00:00")]
    [TestCase("every month", "2027-02-01 00:00", "2027-03-01 00:00", "2027-04-01 00:00")]
    [TestCase("every 3 months", "2027-04-01 00:00", "2027-07-01 00:00", "2027-10-01 00:00", "2028-01-01 00:00")]
    [TestCase("every year", "2028-01-01 00:00", "2029-01-01 00:00")]
    // Times of day
    [TestCase("every day at 9am", "2027-01-06 09:00", "2027-01-07 09:00")]
    [TestCase("every day at 12:30pm", "2027-01-05 12:30", "2027-01-06 12:30")]
    [TestCase("every day at noon", "2027-01-06 12:00", "2027-01-07 12:00")]
    [TestCase("every day at midnight", "2027-01-06 00:00", "2027-01-07 00:00")]
    [TestCase("every day at hours 9,12,15,18", "2027-01-05 15:00", "2027-01-05 18:00", "2027-01-06 09:00", "2027-01-06 12:00")]
    [TestCase("every 2 hours between 9am and 5pm", "2027-01-05 13:00", "2027-01-05 15:00", "2027-01-05 17:00", "2027-01-06 09:00")]
    // A window past midnight
    [TestCase("every hour between hours 22 and 0", "2027-01-05 22:00", "2027-01-05 23:00", "2027-01-06 00:00", "2027-01-06 22:00")]
    // Weekdays
    [TestCase("every weekday at 9am", "2027-01-06 09:00", "2027-01-07 09:00", "2027-01-08 09:00", "2027-01-11 09:00")]
    [TestCase("every day on weekends", "2027-01-09 00:00", "2027-01-10 00:00", "2027-01-16 00:00")]
    [TestCase("every monday,wednesday,friday at 9am", "2027-01-06 09:00", "2027-01-08 09:00", "2027-01-11 09:00")]
    [TestCase("every friday-monday", "2027-01-08 00:00", "2027-01-09 00:00", "2027-01-10 00:00", "2027-01-11 00:00", "2027-01-15 00:00")]
    // Dates
    [TestCase("every month on the 1st and 15th", "2027-01-15 00:00", "2027-02-01 00:00", "2027-02-15 00:00")]
    [TestCase("every month on 31 at 9am", "2027-01-31 09:00", "2027-03-31 09:00", "2027-05-31 09:00", "2027-07-31 09:00")]
    [TestCase("every 3 days between the 1st and 15th of each month", "2027-01-07 00:00", "2027-01-10 00:00", "2027-01-13 00:00", "2027-02-01 00:00")]
    [TestCase("every 3 months on the 15th at 9am", "2027-01-15 09:00", "2027-04-15 09:00", "2027-07-15 09:00")]
    // Months and years
    [TestCase("every year on april 10 at 9am", "2027-04-10 09:00", "2028-04-10 09:00")]
    [TestCase("every month on the 15th in january,april", "2027-01-15 00:00", "2027-04-15 00:00", "2028-01-15 00:00")]
    [TestCase("every monday in december at 2pm", "2027-12-06 14:00", "2027-12-13 14:00", "2027-12-20 14:00", "2027-12-27 14:00", "2028-12-04 14:00")]
    [TestCase("every year on february 29 at 9am", "2028-02-29 09:00", "2032-02-29 09:00")]
    public void EveryScheduler_Runs(string phrase, params string[] expected) => Assert.Multiple(() =>
    {
        foreach (var scheduler in EveryScheduler.Names)
        {
            Assert.That(Runs(phrase, scheduler, expected.Length), Is.EqualTo(expected), scheduler);
        }
    });

    [TestCase("every month on last day at 9am", "2027-01-31 09:00", "2027-02-28 09:00", "2027-03-31 09:00", "2027-04-30 09:00")]
    [TestCase("every month on day before last at 9am", "2027-01-30 09:00", "2027-02-27 09:00", "2027-03-30 09:00")]
    [TestCase("every month on 3rd to last day at 9am", "2027-01-29 09:00", "2027-02-26 09:00", "2027-03-29 09:00")]
    [TestCase("every month on last weekday at 9am", "2027-01-29 09:00", "2027-02-26 09:00", "2027-03-31 09:00", "2027-04-30 09:00", "2027-05-31 09:00")]
    [TestCase("every month on weekday nearest the 15th at 9am", "2027-01-15 09:00", "2027-02-15 09:00", "2027-03-15 09:00", "2027-04-15 09:00", "2027-05-14 09:00")]
    [TestCase("every month on 3rd friday at 9am", "2027-01-15 09:00", "2027-02-19 09:00", "2027-03-19 09:00")]
    [TestCase("every month on last friday at 9am", "2027-01-29 09:00", "2027-02-26 09:00", "2027-03-26 09:00")]
    [TestCase("every 3 months on last day at 9am", "2027-01-31 09:00", "2027-04-30 09:00", "2027-07-31 09:00", "2027-10-31 09:00")]
    public void HangfireAndQuartz_Run(string phrase, params string[] expected) => Assert.Multiple(() =>
    {
        Assert.That(Runs(phrase, "Hangfire", expected.Length), Is.EqualTo(expected), "Hangfire");
        Assert.That(Runs(phrase, "Quartz", expected.Length), Is.EqualTo(expected), "Quartz");
    });

    /// <summary>Uneven intervals go on across the end of an hour, a day and a month. Weeks are in <see cref="PhraseRows.CalendarIntervals"/>.</summary>
    [TestCase("every 45 minutes at 9am", "2027-01-06 09:00", "2027-01-06 09:45", "2027-01-06 10:30", "2027-01-06 11:15")]
    [TestCase("every 90 minutes at 9am", "2027-01-06 09:00", "2027-01-06 10:30", "2027-01-06 12:00")]
    [TestCase("every 36 hours at 9am", "2027-01-06 09:00", "2027-01-07 21:00", "2027-01-09 09:00")]
    [TestCase("every 10 days at 9am", "2027-01-06 09:00", "2027-01-16 09:00", "2027-01-26 09:00", "2027-02-05 09:00")]
    [TestCase("every 5 months on the 10th at 9am", "2027-01-10 09:00", "2027-06-10 09:00", "2027-11-10 09:00", "2028-04-10 09:00")]
    public void Quartz_Counts(string phrase, params string[] expected) =>
        Assert.That(Runs(phrase, "Quartz", expected.Length), Is.EqualTo(expected));

    /// <summary>Cron has no uneven intervals, so the count starts again on the 1st</summary>
    [TestCase("every 2 days at 9am", "2027-01-07 09:00", "2027-01-09 09:00")]
    [TestCase("every 10 days at 9am", "2027-01-11 09:00", "2027-01-21 09:00", "2027-01-31 09:00", "2027-02-01 09:00")]
    [TestCase("every 14 days at 9am", "2027-01-15 09:00", "2027-02-01 09:00", "2027-02-15 09:00")]
    [TestCase("every 90 minutes", "2027-01-05 14:00", "2027-01-05 16:00", "2027-01-05 18:00")]
    public void RelaxedCron_Runs(string phrase, params string[] expected) => Assert.Multiple(() =>
    {
        foreach (var scheduler in new[] { "Unix cron", "NCrontab", "Hangfire" })
        {
            Assert.That(Runs(phrase, scheduler, expected.Length, TranslationMode.Relaxed), Is.EqualTo(expected), scheduler);
        }
    });

    [TestCase("NCrontab")]
    [TestCase("Hangfire")]
    [TestCase("Quartz")]
    public void Every30Seconds_RunsTwiceAMinute(string scheduler) => Assert.That(
        Run("every 30 seconds", scheduler, 3, TranslationMode.Strict).Select(run => run.ToString("HH:mm:ss", null)),
        Is.EqualTo(new[] { "12:01:00", "12:01:30", "12:02:00" }));

    private static IEnumerable<string> Runs(string phrase, string scheduler, int count, TranslationMode mode = TranslationMode.Strict) =>
        Run(phrase, scheduler, count, mode).Select(run => run.ToString("yyyy-MM-dd HH:mm", null));

    private static IReadOnlyList<LocalDateTime> Run(string phrase, string scheduler, int count, TranslationMode mode)
    {
        if (scheduler == "Quartz")
        {
            return QuartzConverting.LocalRuns(QuartzConverting.AcceptTrigger(phrase, now: Now, mode: mode), "UTC", count);
        }

        // No Unix engine exists for .NET. Hangfire reads its 5 fields the same way.
        ICronEngine engine = scheduler == "NCrontab" ? new NCrontabEngine() : new HangfireEngine();
        return engine.Next(EveryScheduler.Accept(phrase, scheduler, mode).Value, DateTimeZone.Utc, Now, count);
    }
}
