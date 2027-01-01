using HumanCron.Cron;
using HumanCron.Models;
using HumanCron.Parsing;
using HumanCron.Tests.Converters;
using HumanCron.Tests.Cron;
using NodaTime;
using Quartz;
using Quartz.Extensibility;

namespace HumanCron.Tests.Matrix;

/// <summary>
/// Phrases that relaxed mode changes, through the public converters: what runs, and what the warning says
/// </summary>
[TestFixture]
public class RelaxedMatrixTests
{
    private const string Rule = "WKST=SU";

    private static IReadOnlyList<string> Adjusted(IEnumerable<ParseWarning> warnings) =>
        warnings.Where(warning => warning.Kind == ParseWarningKind.Adjusted).Select(warning => warning.Message).ToList();

    [Test]
    public void CronTargets_RunWhatTheRelaxerFinds([Values("every 2 days", "every month on 31 at 9am", "every 2 weeks on monday", "every 30 seconds", "every day in year 2027")] string phrase)
    {
        Assert.Multiple(() =>
        {
            Check(UnixConverting.Accept(phrase, mode: TranslationMode.Relaxed), CronDialect.Unix);
            Check(NCrontabConverting.Accept(phrase, mode: TranslationMode.Relaxed), CronDialect.NCrontab);
            Check(HangfireConverting.Accept(phrase, mode: TranslationMode.Relaxed), CronDialect.Hangfire);
        });

        void Check(ParseResult<string>.Success result, CronDialect dialect)
        {
            Assert.That(result.Value, Is.EqualTo(Relaxing.Cron(phrase, dialect)));
            Assert.That(Adjusted(result.Warnings), Is.EqualTo(Relaxing.Messages(phrase, dialect)));
        }
    }

    [TestCase("every blursday")]
    [TestCase("every day at 25:00")]
    public void TextThatIsNotAPhrase_IsNotUnderstoodByAnyTarget(string phrase)
    {
        UnixConverting.Refuse(phrase, reason: ParseErrorReason.NotUnderstood, mode: TranslationMode.Relaxed);
        NCrontabConverting.Refuse(phrase, reason: ParseErrorReason.NotUnderstood, mode: TranslationMode.Relaxed);
        HangfireConverting.Refuse(phrase, ParseErrorReason.NotUnderstood, TranslationMode.Relaxed);
        QuartzConverting.Refuse(phrase, ParseErrorReason.NotUnderstood, TranslationMode.Relaxed);
    }

    /// <summary>Phrase, cron, and what runs as the warning says it</summary>
    [TestCase("every month on 31 at 9am", "0 0 9 L * ?", "Quartz would skip the months without a 31st. This runs on the last day of every month at 9am.")]
    [TestCase("every month on the 15th and 31st at 9am", "0 0 9 15,L * ?", "Quartz would skip the months without a 31st. This runs on the 15th and the last day of every month at 9am.")]
    [TestCase("every month on monday at 9am", "0 0 9 ? * MON#1", "\"every month on monday\" does not say which one, so Quartz uses the first. This runs on the 1st Monday of every month at 9am.")]
    [TestCase("every year on february 30", "0 0 0 L 2 ?", "There is no 30th in February, so Quartz would never run then. This runs every year on the last day of February.")]
    [TestCase("every 5 months on april 10", "0 0 0 10 4 ?", "\"every 5 months\" and \"in april\" both say which months to run in, so Quartz uses only \"in april\". This runs every year on April 10.")]
    [TestCase("every 45 minutes on monday", "0 */45 * ? * MON", "Quartz cannot run every 45 minutes on Monday, because it can run this interval only without such limits. This runs at minutes 0 and 45 of every hour, every Monday.")]
    [TestCase("every 90 minutes on monday in year 2027", "0 0 */2 ? * MON 2027", "Quartz cannot run every 90 minutes on Monday, because it can run this interval only without such limits. This runs every 2 hours, every Monday in 2027.")]
    [TestCase("every 2 days on monday", "0 0 0 ? * MON", "Quartz cannot run every 2 days on Monday, because that is not a whole number of weeks. This runs every Monday.")]
    [TestCase("every 2 weeks between the 1st and 7th", "0 0 0 1 * ?", "Quartz cannot run every 2 weeks between the 1st and 7th, because it can run this interval only without such limits. This runs on the 1st of every month.")]
    [TestCase("every 30 minutes between 9am and 5pm", "0 */30 9-16 * * ?", "Quartz cannot stop at 5pm, because it can only stop at the end of an hour. This runs every 30 minutes from 9am to 4:30pm.")]
    [TestCase("every day at 9am in year 2026", "0 0 9 * * ?", "The year 2026 has passed, so Quartz leaves out the year. This runs every day at 9am.")]
    [TestCase("every day in year 9999", "0 0 0 * * ?", "Quartz cannot plan as far ahead as the year 9999, so Quartz leaves out the year. This runs every day.")]
    [TestCase("every year on january 4 in year 2027", "0 0 0 4 1 ?", "No time is left in 2027 that fits this schedule, so Quartz leaves out the year. This runs every year on January 4.")]
    [TestCase("every month on february 29 in year 2027", "0 0 0 L 2 ? 2027", "There is no 29th in February, so Quartz would never run then. This runs on the last day of February in 2027.")]
    public void Quartz_RunsCron(string phrase, string cron, string message)
    {
        var result = QuartzConverting.Accept(phrase, mode: TranslationMode.Relaxed);

        Assert.That(((ICronTrigger)result.Value.Build()).CronExpressionString, Is.EqualTo(cron));
        Assert.That(result.Warnings, Is.EqualTo(new[] { new ParseWarning(ParseWarningKind.Adjusted, message) }));
    }

    /// <summary>Phrase, the parts of the rule that say how often and on which day, the warning, and the first runs</summary>
    [TestCase("every 5 months on 31 at 9am", $"FREQ=MONTHLY;INTERVAL=5;{Rule};BYMONTHDAY=-1;",
        "Quartz would skip the months without a 31st. This runs every 5 months on the last day of the month at 9am.",
        "2027-01-31 09:00", "2027-06-30 09:00", "2027-11-30 09:00", "2028-04-30 09:00")]
    [TestCase("every 2 years on february 29 at 9am", $"FREQ=YEARLY;INTERVAL=2;{Rule};BYMONTH=2;BYMONTHDAY=-1;",
        "Quartz would skip the years without a 29th in February. This runs every 2 years on the last day of February at 9am.",
        "2027-02-28 09:00", "2029-02-28 09:00")]
    [TestCase("every 5 months on the 15th and 31st", $"FREQ=MONTHLY;INTERVAL=5;{Rule};BYMONTHDAY=15,-1;",
        "Quartz would skip the months without a 31st. This runs every 5 months on the 15th and the last day of the month.",
        "2027-01-15 00:00", "2027-01-31 00:00", "2027-06-15 00:00", "2027-06-30 00:00")]
    [TestCase("every monday between the 1st and 7th", $"FREQ=MONTHLY;INTERVAL=1;{Rule};BYMONTHDAY=1,2,3,4,5,6,7;BYDAY=MO;",
        "\"on monday\" and \"between the 1st and 7th\" both say which day to run, so Quartz runs on the days that are both. This runs every Monday that falls on the 1st to 7th of every month.",
        "2027-02-01 00:00", "2027-03-01 00:00", "2027-04-05 00:00")]
    [TestCase("every 5 months on monday between the 1st and 7th", $"FREQ=MONTHLY;INTERVAL=5;{Rule};BYMONTHDAY=1,2,3,4,5,6,7;BYDAY=MO;",
        "\"on monday\" and \"between the 1st and 7th\" both say which day to run, so Quartz runs on the days that are both. This runs every 5 months on each Monday that falls on the 1st to 7th of the month.",
        "2027-02-01 00:00", "2027-07-05 00:00", "2027-12-06 00:00")]
    [TestCase("every 2 years on monday between the 1st and 7th in april", $"FREQ=YEARLY;INTERVAL=2;{Rule};BYMONTH=4;BYMONTHDAY=1,2,3,4,5,6,7;BYDAY=MO;",
        "\"on monday\" and \"between the 1st and 7th\" both say which day to run, so Quartz runs on the days that are both. This runs every 2 years on each Monday that falls on the 1st to 7th of April.",
        "2027-04-05 00:00", "2029-04-02 00:00")]
    [TestCase("every 10 days on monday", $"FREQ=WEEKLY;INTERVAL=2;{Rule};BYDAY=MO;",
        "Quartz cannot run every 10 days on Monday, because that is not a whole number of weeks. This runs every 2 weeks on Monday.",
        "2027-01-11 00:00", "2027-01-25 00:00")]
    [TestCase("every 10 days on weekdays", $"FREQ=DAILY;INTERVAL=10;{Rule};BYDAY=MO,TU,WE,TH,FR;",
        "\"every 10 days\" and \"on weekdays\" both say which day to run, so Quartz uses both. This runs every 10 days, but only on Monday to Friday.",
        "2027-01-06 00:00", "2027-01-26 00:00", "2027-02-05 00:00", "2027-02-15 00:00", "2027-02-25 00:00", "2027-03-17 00:00")]
    [TestCase("every 30 days on weekdays", $"FREQ=WEEKLY;INTERVAL=4;{Rule};BYDAY=MO;",
        "Quartz cannot run every 30 days on weekdays, because that is not a whole number of weeks. This runs every 4 weeks on Monday.",
        "2027-01-11 00:00", "2027-02-08 00:00")]
    [TestCase("every 5 months on monday", $"FREQ=MONTHLY;INTERVAL=5;{Rule};BYDAY=1MO;",
        "\"every 5 months on monday\" does not say which one, so Quartz uses the first. This runs every 5 months on the 1st Monday of the month.",
        "2027-02-01 00:00", "2027-07-05 00:00")]
    [TestCase("every 2 years on last day", $"FREQ=YEARLY;INTERVAL=2;{Rule};BYMONTH=12;BYMONTHDAY=-1;",
        "\"every 2 years on last day\" does not say which month, so Quartz uses December. This runs every 2 years on the last day of December.",
        "2027-12-31 00:00", "2029-12-31 00:00")]
    [TestCase("every 5 months on weekday nearest the 15th", $"FREQ=MONTHLY;INTERVAL=5;{Rule};BYMONTHDAY=15;",
        "Quartz cannot combine \"every 5 months\" with the weekday nearest the 15th. This runs every 5 months on the 15th of the month.",
        "2027-01-15 00:00", "2027-06-15 00:00")]
    [TestCase("every 5 months on weekday nearest the 30th", $"FREQ=MONTHLY;INTERVAL=5;{Rule};BYDAY=MO,TU,WE,TH,FR;BYSETPOS=-1;",
        "Quartz cannot combine \"every 5 months\" with the weekday nearest the 30th. This runs every 5 months on the last day from Monday to Friday of the month.",
        "2027-01-29 00:00", "2027-06-30 00:00")]
    [TestCase("every 2 years on last weekday in january,june", $"FREQ=YEARLY;INTERVAL=2;{Rule};BYMONTH=1,6;BYMONTHDAY=-1;",
        "Quartz cannot combine \"every 2 years\" with the last weekday of the month in more than one month. This runs every 2 years on the last day of January and June.",
        "2027-01-31 00:00", "2027-06-30 00:00", "2029-01-31 00:00")]
    [TestCase("every 2 weeks between 9am and 5pm at minutes 0,30 on monday", $"FREQ=WEEKLY;INTERVAL=2;{Rule};BYDAY=MO;BYHOUR=9,10,11,12,13,14,15,16;",
        "Quartz cannot stop at 5pm, because it can only stop at the end of an hour. This runs every 30 minutes from 9am to 4:30pm, every 2 weeks on Monday.",
        "2027-01-11 09:00", "2027-01-11 09:30")]
    [TestCase("every 2 weeks on monday in year 2026", $"FREQ=WEEKLY;INTERVAL=2;{Rule};BYDAY=MO;",
        "The year 2026 has passed, so Quartz leaves out the year. This runs every 2 weeks on Monday.",
        "2027-01-11 00:00", "2027-01-25 00:00")]
    [TestCase("every 1000 years on april 10", $"FREQ=YEARLY;INTERVAL=100;{Rule};BYMONTH=4;BYMONTHDAY=10;",
        "Quartz plans about 100 years ahead, so \"every 1000 years on april 10th\" would run only once. This runs every 100 years on April 10.",
        "2027-04-10 00:00", "2127-04-10 00:00")]
    public void Quartz_RunsARule(string phrase, string rule, string message, params string[] runs)
    {
        foreach (var zone in new[] { "America/New_York", "America/Phoenix" })
        {
            var trigger = QuartzConverting.AcceptTrigger(phrase, zone, mode: TranslationMode.Relaxed);

            Assert.That(((IRecurrenceTrigger)trigger).RecurrenceRule, Does.StartWith(rule));
            Assert.That(
                QuartzConverting.LocalRuns(trigger, zone, runs.Length).Select(run => run.ToString("yyyy-MM-dd HH:mm", null)), Is.EqualTo(runs));
            Assert.That(
                ((ParseResult<TriggerBuilder<IJob>>.Success)QuartzConverting.ConvertToTrigger(phrase, zone, TranslationMode.Relaxed)).Warnings,
                Is.EqualTo(new[] { new ParseWarning(ParseWarningKind.Adjusted, message) }));
        }
    }

    /// <summary>Quartz counts these itself, so relaxed mode changes nothing</summary>
    [TestCase("every 2 days")]
    [TestCase("every 45 minutes")]
    [TestCase("every 45 minutes at 9am")]
    [TestCase("every 2 weeks on friday")]
    [TestCase("every 2 weeks on friday in year 2027")]
    [TestCase("every 7 days")]
    [TestCase("every 5 months")]
    [TestCase("every 10 months on last friday")]
    [TestCase("every 18 months on the 31st")]
    [TestCase("every 4 years on february 29")]
    [TestCase("every 5 months on 5th friday")]
    [TestCase("every month on weekday nearest the 31st")]
    public void WhatQuartzRunsItself_IsTheSameAsInStrictMode(string phrase)
    {
        var strict = QuartzConverting.Accept(phrase, "America/New_York");
        var relaxed = QuartzConverting.Accept(phrase, "America/New_York", mode: TranslationMode.Relaxed);

        Assert.That(relaxed.Warnings, Is.EqualTo(strict.Warnings));
        Assert.That(
            QuartzConverting.LocalRuns(QuartzConverting.AcceptTrigger(phrase, "America/New_York", mode: TranslationMode.Relaxed), "America/New_York", 20),
            Is.EqualTo(QuartzConverting.LocalRuns(QuartzConverting.AcceptTrigger(phrase, "America/New_York"), "America/New_York", 20)));
    }

    /// <summary>Every 2 weeks between the 1st and 31st is every 2 weeks, so nothing differs from the phrase</summary>
    [Test]
    public void RangeOfAllDays_DoesNotLimitWeeks()
    {
        var result = QuartzConverting.ConvertToTrigger("every 2 weeks on monday between the 1st and 31st", mode: TranslationMode.Relaxed);

        Assert.That(((ParseResult<TriggerBuilder<IJob>>.Success)result).Warnings, Is.Empty);
    }

    [TestCase("every 45 minutes in year 2027", "Quartz cannot run every 45 minutes only in the year 2027. This runs every 45 minutes.")]
    [TestCase("every 45 minutes at 9am in year 2027", "Quartz cannot run every 45 minutes only in the year 2027. This runs every 45 minutes, counted from 9am.")]
    public void CalendarInterval_LosesOnlyItsYear(string phrase, string message)
    {
        var trigger = (ICalendarIntervalTrigger)QuartzConverting.AcceptTrigger(phrase, mode: TranslationMode.Relaxed);

        Assert.That((trigger.RepeatInterval, trigger.RepeatIntervalUnit), Is.EqualTo((45, IntervalUnit.Minute)));
        Assert.That(Adjusted(QuartzConverting.Accept(phrase, mode: TranslationMode.Relaxed).Warnings), Is.EqualTo(new[] { message }));
    }

    /// <summary>A rule that runs in every month does not count, so it needs no start time, except to wait for a later year</summary>
    [TestCase("every monday between the 1st and 7th", false)]
    [TestCase("every monday between the 1st and 7th in year 2028", true)]
    [TestCase("every 5 months on 31", true)]
    public void StartTime_IsOnlyNeededToCount(string phrase, bool needed) => Assert.That(
        QuartzConverting.NeedsStartTime(QuartzConverting.Accept(phrase, mode: TranslationMode.Relaxed)), Is.EqualTo(needed));

    [Test]
    public void Warnings_HaveAStableOrder()
    {
        Assert.That(
            UnixConverting.Accept("every 2 years on the 30th at 11pm in february,march", "America/New_York", mode: TranslationMode.Relaxed).Warnings.Select(warning => warning.Kind),
            Is.EqualTo(new[] { ParseWarningKind.Adjusted, ParseWarningKind.Adjusted, ParseWarningKind.Adjusted, ParseWarningKind.ClockChange }));
        Assert.That(
            NCrontabConverting.Accept("every month on 5th monday at 11pm", "America/New_York", mode: TranslationMode.Relaxed).Warnings.Select(warning => warning.Kind),
            Is.EqualTo(new[] { ParseWarningKind.Adjusted, ParseWarningKind.SkipsDates, ParseWarningKind.ClockChange }));
        Assert.That(
            QuartzConverting.Accept("every 2 weeks on monday in year 2026", mode: TranslationMode.Relaxed).Warnings.Select(warning => warning.Kind),
            Is.EqualTo(new[] { ParseWarningKind.Adjusted, ParseWarningKind.StartTimeRequired }));
    }

    /// <summary>
    /// A zone that this computer does not know cannot be stored with a trigger. Relaxed mode runs in UTC instead.
    /// </summary>
    [TestCase("every day at 9am", "0 30 3 * * ?")]
    [TestCase("every monday at 1am", "0 30 19 ? * SUN")]
    [TestCase("every month on the 1st at 1am", "0 30 19 L * ?")]
    [TestCase("every month on the 1st and 15th at 1am", "0 30 19 14,L * ?")]
    [TestCase("every month on the 1st, 11th, 21st at 1am", "0 30 19 10,20,L * ?")]
    [TestCase("every month on day before last at 1am", "0 30 19 L-2 * ?")]
    [TestCase("every year at 1am in year 2028", "0 30 19 31 12 ? 2027")]
    [TestCase("every month on 1st monday at 1am", "0 30 0 ? * MON#1",
        "This computer does not recognize the time zone 'UTC+05:30', so Quartz uses cron in UTC. This runs on the 1st Monday of every month at 6am.",
        "1am in UTC+05:30 is 7:30pm the day before in UTC, and Quartz cron cannot move these days to the day before. So 1am moves to 6am. This runs on the 1st Monday of every month at 6am.")]
    public void ZoneThatThisComputerDoesNotKnow_RunsInUtc(string phrase, string cron, params string[] messages)
    {
        Assert.That(QuartzConverting.Refuse(phrase, user: "UTC+05:30"), Does.Contain("does not recognize"));

        var result = QuartzConverting.Accept(phrase, "UTC+05:30", mode: TranslationMode.Relaxed);
        var trigger = (ICronTrigger)result.Value.Build();

        Assert.That(trigger.CronExpressionString, Is.EqualTo(cron));
        Assert.That(trigger.TimeZone, Is.EqualTo(TimeZoneInfo.Utc));
        Assert.That(result.Warnings.Select(warning => warning.Message), Is.EqualTo(messages));
    }

    [Test]
    public void ClockChangeInAZoneThatThisComputerDoesNotKnow_NamesUtc()
    {
        // Quartz runs the trigger in UTC, whatever the zone of the server is
        var warning = ClockChangeDetector.Detect(
            Compiling.Accept("every day at 9am"), DateTimeZoneProviders.Tzdb["America/New_York"], RunZone.Utc, QuartzConverting.Now);

        Assert.That(warning!.Message, Does.StartWith("The time difference between America/New_York and UTC changes."));
    }

    [TestCase("every 45 minutes at 9am")]
    [TestCase("every 2 days")]
    public void IntervalInAZoneThatThisComputerDoesNotKnow_StaysExact(string phrase)
    {
        var trigger = QuartzConverting.AcceptTrigger(phrase, "UTC+05:30", mode: TranslationMode.Relaxed);
        var known = QuartzConverting.AcceptTrigger(phrase, "Asia/Kolkata"); // the same difference all year

        Assert.That(Adjusted(QuartzConverting.Accept(phrase, "UTC+05:30", mode: TranslationMode.Relaxed).Warnings), Is.Empty);
        Assert.That(QuartzConverting.Runs(trigger).Take(100), Is.EqualTo(QuartzConverting.Runs(known).Take(100)));
    }

    /// <summary>
    /// A date that a month lacks must not sound as if it ran there
    /// </summary>
    [TestCase("every 2 weeks between the 30th and 31st", "This runs on the 30th of every month that has one.")]
    [TestCase("every month between the 15th and 31st in april,june in year 2027", "This runs every year on the 15th to 30th of April and June.")]
    [TestCase("every month between the 25th and 31st at 9am in year 2027", "This runs on the 25th to 31st of every month at 9am, where these dates exist.")]
    [TestCase("every 2 weeks between the 30th and 31st in february,march", "This runs every year on the 30th of February and March, where that day exists.")]
    [TestCase("every month on 5th monday between june and december in year 2027", "This runs every year on the 5th Monday of June, July, August, September, October, November and December, where that day exists.")]
    [TestCase("every day between the 1st and 28th in year 2027", "This runs on the 1st to 28th of every month.")]
    public void DatesThatAMonthLacks_AreNotPromised(string phrase, string runs) => Assert.That(
        Adjusted(NCrontabConverting.Accept(phrase, mode: TranslationMode.Relaxed).Warnings), Has.Count.EqualTo(1).And.All.EndsWith($" {runs}"));
}
