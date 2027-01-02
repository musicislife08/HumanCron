using HumanCron.Models;
using HumanCron.Tests.Converters;
using NodaTime;
using Quartz;
using Quartz.Extensibility;

namespace HumanCron.Tests.Matrix;

/// <summary>
/// Intervals that cron cannot run. Quartz counts them from a start time: days and longer with a recurrence rule,
/// which keeps the local time, and shorter ones with a calendar interval. Conversion time is Tuesday,
/// January 5, 2027, 12:00 UTC.
/// </summary>
[TestFixture]
public class QuartzUnevenIntervalTests
{
    private static readonly string[] Zones = ["America/New_York", "America/Phoenix"];

    private static readonly string[][] MoreRecurrences =
    [
        ["every 2 days at 9am", "2027-01-05 09:00", "2027-01-07 09:00", "2027-01-09 09:00"],
        ["every 10 days at 9am", "2027-01-05 09:00", "2027-01-15 09:00", "2027-01-25 09:00", "2027-02-04 09:00"],
        ["every 48 hours at 9am", "2027-01-05 09:00", "2027-01-07 09:00", "2027-01-09 09:00"],
        ["every 2 days at hours 9,17", "2027-01-05 09:00", "2027-01-05 17:00", "2027-01-07 09:00"],
        ["every 2 days in february", "2027-02-01 00:00", "2027-02-03 00:00", "2027-02-05 00:00"],
        ["every 5 months on the 15th at 9am", "2027-01-15 09:00", "2027-06-15 09:00", "2027-11-15 09:00", "2028-04-15 09:00"],
        ["every 5 months on 3rd friday at 9am", "2027-01-15 09:00", "2027-06-18 09:00", "2027-11-19 09:00", "2028-04-21 09:00"],
        ["every 5 months on the 1st and 15th", "2027-01-15 00:00", "2027-06-01 00:00", "2027-06-15 00:00", "2027-11-01 00:00"],
        ["every 5 months on 31", "2027-01-31 00:00", "2029-07-31 00:00", "2029-12-31 00:00", "2030-05-31 00:00"],
        ["every 5 months on last day at 9am", "2027-01-31 09:00", "2027-06-30 09:00", "2027-11-30 09:00", "2028-04-30 09:00"],
        ["every 5 months on 3rd to last day", "2027-01-29 00:00", "2027-06-28 00:00", "2027-11-28 00:00"],
        ["every 5 months on last friday", "2027-01-29 00:00", "2027-06-25 00:00", "2027-11-26 00:00"],
        ["every 5 months on last weekday at hours 9,17", "2027-01-29 09:00", "2027-01-29 17:00", "2027-06-30 09:00", "2027-06-30 17:00"],
        ["every 5 months on weekday nearest the 1st", "2027-02-01 00:00", "2027-07-01 00:00", "2027-12-01 00:00", "2028-05-01 00:00", "2028-10-02 00:00"],
        ["every 5 months on weekday nearest the 31st", "2027-01-29 00:00", "2027-06-30 00:00", "2027-11-30 00:00"],
        ["every 2 years on the 15th", "2027-01-15 00:00", "2029-01-15 00:00"],
        ["every 2 years at 9am", "2028-01-01 09:00", "2030-01-01 09:00"],
        ["every 24 months on the 15th", "2027-01-15 00:00", "2029-01-15 00:00"],
        ["every 2 years on 3rd friday", "2027-01-15 00:00", "2029-01-19 00:00"],
        ["every 36 months on the 31st", "2027-01-31 00:00", "2030-01-31 00:00"],
        ["every 2 years in april", "2027-04-01 00:00", "2029-04-01 00:00"],
        ["every 2 years on the 15th in january,june", "2027-01-15 00:00", "2027-06-15 00:00", "2029-01-15 00:00"],
        ["every 2 years on last day in february", "2027-02-28 00:00", "2029-02-28 00:00", "2031-02-28 00:00"],
        ["every 24 months on april 10 at 9am", "2027-04-10 09:00", "2029-04-10 09:00"],
        ["every 14 days on monday", "2027-01-11 00:00", "2027-01-25 00:00"],
    ];

    private static IEnumerable<TestCaseData> RecurrenceRows() =>
        from row in PhraseRows.CalendarIntervals.Concat(MoreRecurrences)
        from zone in Zones
        select new TestCaseData(row[0], zone, row.Skip(1).ToArray());

    [TestCaseSource(nameof(RecurrenceRows))]
    public void Recurrence_KeepsTheLocalTime(string phrase, string zone, string[] expected)
    {
        var trigger = QuartzConverting.AcceptTrigger(phrase, zone);

        Assert.That(trigger, Is.InstanceOf<IRecurrenceTrigger>());
        Assert.That(((IRecurrenceTrigger)trigger).TimeZone.Id, Is.EqualTo(zone));
        Assert.That(
            QuartzConverting.LocalRuns(trigger, zone, expected.Length).Select(run => run.ToString("yyyy-MM-dd HH:mm", null)),
            Is.EqualTo(expected));
    }

    /// <summary>Calendar intervals count real time, so the local time moves by an hour on March 14 in New York</summary>
    [TestCase("every 45 minutes at 9am", "America/New_York", "2027-01-05T14:00:00Z", "00:45:00")]
    [TestCase("every 45 minutes at 9am", "America/Phoenix", "2027-01-05T16:00:00Z", "00:45:00")]
    [TestCase("every 5 hours", "America/New_York", "2027-01-05T12:00:00Z", "05:00:00")]
    [TestCase("every 5 hours at 9am", "America/Phoenix", "2027-01-05T16:00:00Z", "05:00:00")]
    [TestCase("every 90 minutes", "America/New_York", "2027-01-05T12:00:00Z", "01:30:00")]
    [TestCase("every 90 minutes", "America/Phoenix", "2027-01-05T12:00:00Z", "01:30:00")]
    [TestCase("every 45 seconds", "America/New_York", "2027-01-05T12:00:00Z", "00:00:45")]
    [TestCase("every 36 hours", "America/New_York", "2027-01-05T12:00:00Z", "1.12:00:00")]
    public void CalendarInterval_IsExactlyAsLongAsThePhraseSays(string phrase, string zone, string first, string interval)
    {
        var trigger = QuartzConverting.AcceptTrigger(phrase, zone);
        var length = Duration.FromTimeSpan(TimeSpan.Parse(interval));
        var start = Instant.FromDateTimeOffset(DateTimeOffset.Parse(first));

        Assert.That(trigger, Is.InstanceOf<ICalendarIntervalTrigger>());
        Assert.That(((ICalendarIntervalTrigger)trigger).TimeZone.Id, Is.EqualTo(zone));
        Assert.That(
            QuartzConverting.Runs(trigger).Take(3000),
            Is.EqualTo(Enumerable.Range(0, 3000).Select(index => start + length * index)));
    }

    [Test]
    public void WithoutADayOrTime_QuartzCountsFromTheStartOfTheTrigger()
    {
        // 7:00am in New York is not midnight, and January 31 is not the 1st
        var now = Instant.FromUtc(2027, 1, 31, 12, 0);

        Assert.Multiple(() =>
        {
            Assert.That(Run("every 2 weeks"), Is.EqualTo(new[] { "2027-01-31 07:00", "2027-02-14 07:00", "2027-02-28 07:00" }));
            Assert.That(Run("every 10 days"), Is.EqualTo(new[] { "2027-01-31 07:00", "2027-02-10 07:00", "2027-02-20 07:00" }));
            Assert.That(Run("every 5 months"), Is.EqualTo(new[] { "2027-01-31 07:00", "2027-06-30 07:00", "2027-11-30 07:00" }));
            Assert.That(Run("every 2 years"), Is.EqualTo(new[] { "2027-01-31 07:00", "2029-01-31 07:00", "2031-01-31 07:00" }));
        });

        IEnumerable<string> Run(string phrase) =>
            QuartzConverting.LocalRuns(QuartzConverting.AcceptTrigger(phrase, "America/New_York", now), "America/New_York", 3)
                .Select(run => run.ToString("yyyy-MM-dd HH:mm", null));
    }

    /// <summary>
    /// The first run is on a midnight that the clocks skip, and earlier days of the same week, month or year fit too
    /// </summary>
    [TestCase("every 2 weeks on weekdays", "Africa/Cairo", "2027-04-29T12:00Z", "2027-04-30 01:00", "2027-05-10 00:00")]
    [TestCase("every 2 weeks on monday,friday", "Africa/Cairo", "2027-04-29T12:00Z", "2027-04-30 01:00", "2027-05-10 00:00")]
    [TestCase("every 2 weeks at hours 0,12 on tuesday,friday", "Africa/Cairo", "2027-04-29T12:00Z", "2027-04-30 01:00", "2027-04-30 12:00", "2027-05-11 00:00")]
    [TestCase("every 5 months on the 1st and 5th", "America/Santiago", "2027-09-04T17:00Z", "2027-09-05 01:00", "2028-02-01 00:00")]
    [TestCase("every 2 years on the 5th in march,september", "America/Santiago", "2027-09-04T17:00Z", "2027-09-05 01:00", "2029-03-05 00:00")]
    [TestCase("every 2 years on the 18th,28th in march", "Asia/Beirut", "2027-03-27T17:00Z", "2027-03-28 01:00", "2029-03-18 00:00")]
    // The skipped midnight starts the week, the month or the year
    [TestCase("every 2 weeks on sunday,saturday", "Asia/Beirut", "2027-03-27T17:00Z", "2027-03-28 01:00", "2027-04-10 00:00", "2027-04-11 00:00")]
#if NET11_0_OR_GREATER
    // .NET 10 does not know that the clocks skipped this midnight (https://github.com/dotnet/runtime/issues/114476, fixed
    // only in .NET 11). It misses many changes before 2027, but of those from
    // 2027 to 2060 only Chile's in September 2037. No zone skips the midnight of a 1st in those years.
    [TestCase("every 5 months on the 1st and 20th", "America/Asuncion", "2017-09-30T17:00Z", "2017-10-01 01:00", "2017-10-20 00:00", "2018-03-01 00:00")]
#endif
    // Only minutes before the change
    [TestCase("every 2 weeks on weekdays", "Africa/Cairo", "2027-04-29T21:59:59Z", "2027-04-30 01:00", "2027-05-10 00:00")]
    // The clocks read 1:10am, so 0:00 and 0:30 have passed
    [TestCase("every 2 weeks on friday at minutes 0,30", "Africa/Cairo", "2027-04-29T22:10Z", "2027-05-07 00:00", "2027-05-07 00:30", "2027-05-21 00:00")]
    [TestCase("every 2 weeks at hours 2,9 on sunday at minutes 0,30", "America/New_York", "2027-03-14T07:10Z", "2027-03-14 09:00", "2027-03-14 09:30", "2027-03-28 02:00")]
    public void FirstRunOnASkippedMidnight_HasNoEarlierRuns(string phrase, string zone, string now, params string[] expected)
    {
        var moment = Instant.FromDateTimeOffset(DateTimeOffset.Parse(now));
        var trigger = QuartzConverting.AcceptTrigger(phrase, zone, moment);

        Assert.That(
            QuartzConverting.LocalRuns(trigger, zone, expected.Length).Select(run => run.ToString("yyyy-MM-dd HH:mm", null)),
            Is.EqualTo(expected));
        Assert.That(QuartzConverting.Runs(QuartzConverting.AcceptTrigger(phrase, zone, moment)).First(), Is.GreaterThan(moment));
    }

    /// <summary>February 29 in every counted year that has one, across 2100, which is not a leap year</summary>
    [TestCase("every 2 years on february 29", 2028, 2)]
    [TestCase("every 3 years on february 29", 2028, 3)]
    [TestCase("every 4 years on february 29 at 9am", 2028, 4)]
    [TestCase("every 24 months on february 29", 2028, 2)]
    [TestCase("every 50 years on february 29", 2028, 50)]
    [TestCase("every 4 years between the 29th and 31st in february", 2028, 4)]
    public void February29_RunsInTheCountedLeapYears(string phrase, int first, int interval)
    {
        var expected = Enumerable.Range(0, 2000 / interval).Select(count => first + count * interval).Where(DateTime.IsLeapYear).Take(40).ToList();
        var runs = QuartzConverting.LocalRuns(QuartzConverting.AcceptTrigger(phrase, "America/New_York"), "America/New_York", expected.Count);

        Assert.That(runs.Select(run => run.Date), Is.EqualTo(expected.Select(year => new LocalDate(year, 2, 29))));
        Assert.That(expected[^1], Is.GreaterThan(2100));
    }

    /// <summary>Whatever the phrase leaves open, every start must work, because callers of ToQuartzSchedule choose it</summary>
    [Test]
    public void SeveralYears_WriteTheirMonthIntoTheRule(
        [Values("every 2 years on the 31st", "every 2 years on the 30th", "every 24 months on 5th monday", "every 36 months on the 15th", "every 2 years at 9am")] string phrase)
    {
        var schedule = QuartzConverting.Accept(phrase).Value;
        for (var month = 1; month <= 12; month++)
        {
            var trigger = (IOperableTrigger)TriggerBuilder.Create().WithSchedule(schedule)
                .StartAt(new DateTimeOffset(2027, month, 3, 0, 0, 0, TimeSpan.Zero)).Build();

            Assert.That(((IRecurrenceTrigger)trigger).RecurrenceRule, Does.Contain("FREQ=YEARLY").And.Contain("BYMONTH=1;"));
            Assert.That(QuartzConverting.LocalRuns(trigger, "UTC", 10).Select(run => run.Month), Is.All.EqualTo(1));
        }
    }

    [Test]
    public void YearsWithoutAMonth_StartedOnFebruary29_KeepRunning()
    {
        var trigger = QuartzConverting.AcceptTrigger("every 3 years", now: Instant.FromUtc(2028, 2, 29, 12, 0));

        Assert.That(QuartzConverting.LocalRuns(trigger, "UTC", 4).Select(run => run.Date), Is.EqualTo(new[]
        {
            new LocalDate(2028, 2, 29), new LocalDate(2031, 2, 28), new LocalDate(2034, 2, 28), new LocalDate(2037, 2, 28)
        }));
    }

    [Test]
    public void YearLimit_StartsAndEndsInThatYear([ValueSource(nameof(Zones))] string zone, [Values(2027, 2028)] int year)
    {
        var runs = QuartzConverting.Runs(QuartzConverting.AcceptTrigger($"every 2 weeks on friday at 9am in year {year}", zone)).Take(1000)
            .Select(run => run.InZone(DateTimeZoneProviders.Tzdb[zone]).LocalDateTime).ToList();

        Assert.That(runs, Has.Count.EqualTo(26));
        Assert.That(runs.Select(run => run.Year), Is.All.EqualTo(year));
        Assert.That(runs.Select(run => run.DayOfWeek), Is.All.EqualTo(IsoDayOfWeek.Friday));
        Assert.That(runs.Select(run => run.TimeOfDay), Is.All.EqualTo(new LocalTime(9, 0)));
    }

    /// <summary>December 31 at 11pm in Phoenix is already the next year in UTC</summary>
    [Test]
    public void YearLimit_EndsWithTheYearOfTheUser()
    {
        var runs = QuartzConverting.Runs(QuartzConverting.AcceptTrigger("every 2 days at 11pm in year 2027", "America/Phoenix")).Take(1000)
            .Select(run => run.InZone(DateTimeZoneProviders.Tzdb["America/Phoenix"]).LocalDateTime).ToList();

        Assert.That(runs[^1], Is.EqualTo(new LocalDateTime(2027, 12, 31, 23, 0)));
        Assert.That(runs, Has.Count.EqualTo(181));
    }

    /// <summary>The clocks skip 2:30am on March 14, and midnight on September 5 in Santiago. Quartz then runs an hour later.</summary>
    [TestCase("every 2 weeks on sunday at 2:30am", "America/New_York", "2027-03-13T17:00Z", "2027-03-14 03:30", "2027-03-28 02:30")]
    [TestCase("every 5 months on the 14th at 2:30am", "America/New_York", "2027-03-13T17:00Z", "2027-03-14 03:30", "2027-08-14 02:30")]
    [TestCase("every 2 years on march 14 at 2:30am", "America/New_York", "2027-03-13T17:00Z", "2027-03-14 03:30", "2029-03-14 02:30")]
    [TestCase("every 2 weeks on sunday,monday", "America/Santiago", "2027-09-04T17:00Z", "2027-09-05 01:00", "2027-09-06 00:00", "2027-09-19 00:00")]
    [TestCase("every 5 months on the 5th", "America/Santiago", "2027-09-04T17:00Z", "2027-09-05 01:00", "2028-02-05 00:00")]
    [TestCase("every 2 years on september 5", "America/Santiago", "2027-09-04T17:00Z", "2027-09-05 01:00", "2029-09-05 00:00")]
    [TestCase("every 2 days at 2:30am", "America/New_York", "2027-03-13T17:00Z", "2027-03-15 02:30", "2027-03-17 02:30")]
    [TestCase("every 2 weeks at midnight", "America/Santiago", "2027-09-04T17:00Z", "2027-09-06 00:00", "2027-09-20 00:00")]
    public void FirstRunInAClockChange_IsNotSkipped(string phrase, string zone, string now, params string[] expected)
    {
        var trigger = QuartzConverting.AcceptTrigger(phrase, zone, Instant.FromDateTimeOffset(DateTimeOffset.Parse(now)));

        Assert.That(
            QuartzConverting.LocalRuns(trigger, zone, expected.Length).Select(run => run.ToString("yyyy-MM-dd HH:mm", null)),
            Is.EqualTo(expected));
    }

    [TestCase("every 75 years on february 29", "Quartz", "only once")]
    [TestCase("every 24 months on last day", "which month")]
    [TestCase("every 2 years on last friday", "which month")]
    [TestCase("every 5 months on april 10", "every 5 months", "in april")]
    [TestCase("every 45 minutes in year 2027", "Quartz", "in year 2027", "every 45 minutes between 0 and 59 of each hour in year 2027")]
    [TestCase("every 45 minutes on monday", "Quartz", "on monday", "every 45 minutes between 0 and 59 of each hour on monday")]
    [TestCase("every 90 minutes on monday", "Quartz", "on monday", "every 2 hours on monday")]
    [TestCase("every 5 hours at minutes 0,30", "Quartz", "at minutes 0,30")]
    [TestCase("every 10 days on monday", "Quartz", "on monday")]
    [TestCase("every 2 years on last day", "every 2 years on last day in december")]
    [TestCase("every 2 weeks between 9am and 5pm at minutes 0,30", "Quartz", "5:30pm", "every 2 weeks between hours 9 and 16 at minutes 0,30")]
    [TestCase("every 5 months on weekday nearest the 15th", "Quartz", "weekday nearest the 15th", "every month on weekday nearest the 15th in january,june,november")]
    [TestCase("every 2 years on last weekday in january,june", "Quartz", "on last weekday", "in more than one month")]
    [TestCase("every 5 months on last weekday between hours 0 and 23 between minutes 0 and 59", "Quartz", "more than 366 runs on that day")]
    [TestCase("every 1000 years", "Quartz", "every 1000 years", "only once")]
    [TestCase("every 101 years on the 15th", "Quartz", "only once")]
    public void Refusal_SaysWhatFailed(string phrase, params string[] parts)
    {
        var message = QuartzConverting.Refuse(phrase);

        Assert.That(parts.Where(part => !message.Contains(part)), Is.Empty, message);
    }

    [TestCase("every 2 weeks on monday in year 1900")]
    [TestCase("every 2 weeks on monday in year 2026")]
    [TestCase("every 2 weeks on monday in year 9999")]
    [TestCase("every day in year 1900")]
    [TestCase("every day in year 2026")]
    [TestCase("every day in year 9999")]
    [TestCase("every year on january 4 in year 2027")]
    [TestCase("every 2 years on january 4 in year 2027")]
    [TestCase("every month on february 29 in year 2027")]
    public void YearWithoutARun_IsRefused(string phrase)
    {
        Assert.That(QuartzConverting.Refuse(phrase), Does.Contain("would never run"));
    }

    [TestCase("every 5 months on 31", "There is no 31st in February, April, June, September and November. Those runs are skipped.")]
    [TestCase("every 5 months on 31 in year 2027", "There is no 31st in June and November. Those runs are skipped.")]
    [TestCase("every 2 years on february 29", "There is no 29th in February, except in leap years. Those runs are skipped.")]
    [TestCase("every 50 years on february 29", "There is no 29th in February, except in leap years. Those runs are skipped.")]
    [TestCase("every 2 years on the 20th,29th in february", "There is no 29th in February in the years this runs. Those runs are skipped.")]
    [TestCase("every 4 years on the 20th,29th in february", "There is no 29th in February in the years this runs. Those runs are skipped.")]
    [TestCase("every 5 months on 5th friday", "Not every month has a 5th Friday. Months without one are skipped.")]
    [TestCase("every 2 years on the 30th in february,march", "There is no 30th in February. Those runs are skipped.")]
    [TestCase("every 5 months on weekday nearest the 31st", "There is no 31st in February, April, June, September and November. Those runs happen on the last weekday of the month instead.")]
    public void SkippedDates_GiveAWarning(string phrase, string message)
    {
        var success = (ParseResult<TriggerBuilder<IJob>>.Success)QuartzConverting.ConvertToTrigger(phrase);

        Assert.That(success.Warnings, Is.EqualTo(new[] { new ParseWarning(ParseWarningKind.SkipsDates, message) }));
    }

    /// <summary>The first run is on April 30, 2027, because that March has no 5th Friday. Converted in April, nothing is skipped.</summary>
    [TestCase("every 2 years on 5th friday in march,april,december in year 2027", "2027-01-05T12:00Z", "Not every month has a 5th Friday. Months without one are skipped.")]
    [TestCase("every 2 years on 5th friday in march,april,december in year 2027", "2027-04-05T12:00Z", null)]
    [TestCase("every 2 years on the 30th in february,march in year 2027", "2027-01-05T12:00Z", "There is no 30th in February. Those runs are skipped.")]
    public void MonthsBeforeTheFirstRun_AreSkippedToo(string phrase, string now, string? message) =>
        Assert.That(
            ((ParseResult<TriggerBuilder<IJob>>.Success)QuartzConverting.ConvertToTrigger(phrase, now: Instant.FromDateTimeOffset(DateTimeOffset.Parse(now))))
            .Warnings.Select(warning => warning.Message),
            Is.EqualTo(message is null ? [] : new[] { message }));

    [TestCase("every 24 months on 31")]
    [TestCase("every 4 years on february 29")]
    [TestCase("every 8 years on february 29")]
    [TestCase("every 5 months on the 28th")]
    [TestCase("every 2 years on march 31")]
    [TestCase("every 5 months at 9am")]
    public void DatesThatAlwaysOccur_GiveNoWarning(string phrase) =>
        Assert.That(((ParseResult<TriggerBuilder<IJob>>.Success)QuartzConverting.ConvertToTrigger(phrase)).Warnings, Is.Empty);

    /// <summary>Converted in 2028, the 20th is in a leap year, and so is every 4th year after it</summary>
    [Test]
    public void EveryCountedYearHasTheDate_GivesNoWarning()
    {
        var result = QuartzConverting.ConvertToTrigger("every 4 years on the 20th,29th in february", now: Instant.FromUtc(2028, 1, 5, 12, 0));

        Assert.That(((ParseResult<TriggerBuilder<IJob>>.Success)result).Warnings, Is.Empty);
    }
}
