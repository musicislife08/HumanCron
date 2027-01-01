using HumanCron.Models;
using HumanCron.Cron;
using HumanCron.Cron.Days;
using HumanCron.Parsing;
using HumanCron.Tests.Converters;
using HumanCron.Tests.Engines;
using HumanCron.Tests.Parsing;
using NodaTime;

namespace HumanCron.Tests.Cron;

/// <summary>
/// Moving a schedule from the user's time zone to the server's, seen through the Unix converter
/// </summary>
[TestFixture]
public class CronZoneShifterTests
{
    private const string Phoenix = "America/Phoenix";
    private const string Chicago = "America/Chicago";
    private const string NewYork = "America/New_York";
    private const string Kolkata = "Asia/Kolkata";
    private const string Kathmandu = "Asia/Kathmandu";

    // The day moves with the hour
    [TestCase("every monday at 11pm", Phoenix, "UTC", "0 6 * * 2")]
    [TestCase("every weekday at 11pm", Phoenix, "UTC", "0 6 * * 2-6")]
    [TestCase("every saturday at 11pm", Phoenix, "UTC", "0 6 * * 0")]
    [TestCase("every sunday,saturday at 11pm", Phoenix, "UTC", "0 6 * * 0,1")]
    [TestCase("every sunday at 1am", Kolkata, "UTC", "30 19 * * 6")]
    [TestCase("every monday at hours 18,20", Phoenix, "UTC", "0 1,3 * * 2")]
    [TestCase("every month on the 15th at 11pm", Phoenix, "UTC", "0 6 16 * *")]
    [TestCase("every month on the 27th at 11pm", Phoenix, "UTC", "0 6 28 * *")]
    [TestCase("every month on the 1st, 15th at 11pm", Phoenix, "UTC", "0 6 2,16 * *")]
    [TestCase("every 3 days between the 1st and 15th of each month at 11pm", Phoenix, "UTC", "0 6 2-16/3 * *")]
    [TestCase("every month on the 28th at 1am", Kolkata, "UTC", "30 19 27 * *")]
    [TestCase("every year on april 10 at 11pm", Phoenix, "UTC", "0 6 11 4 *")]
    // Dates that exist in every chosen month can move to any other date of the same month
    [TestCase("every year on january 30 at 11pm", Phoenix, "UTC", "0 6 31 1 *")]
    [TestCase("every year on december 31 at 1am", Kolkata, "UTC", "30 19 30 12 *")]
    // The month moves with the day
    [TestCase("every year", "Asia/Tokyo", "UTC", "0 15 31 12 *")]
    [TestCase("every year", "Europe/Berlin", "UTC", "0 23 31 12 *")]
    [TestCase("every year on december 31 at 6pm", Phoenix, "UTC", "0 1 1 1 *")]
    [TestCase("every year on february 28 at 1am", Kolkata, "UTC", "30 19 27 2 *")]
    [TestCase("every month on the 31st at 1am", Kolkata, "UTC", "30 19 30 1,3,5,7,8,10,12 *")]
    [TestCase("every month on the 30th at 1am", Kolkata, "UTC", "30 19 29 1,3-12 *")]
    [TestCase("every month on the 1st in may,july at 1am", Kolkata, "UTC", "30 19 30 4,6 *")]
    [TestCase("every month on the 31st in january,march,may at 11pm", Phoenix, "UTC", "0 6 1 2,4,6 *")]
    // Every day of every month stays every day, even when only some runs change the day
    [TestCase("every day at hours 9,12", Phoenix, "UTC", "0 16,19 * * *")]
    [TestCase("every day at hours 9,20", Phoenix, "UTC", "0 3,16 * * *")]
    [TestCase("every day at 11pm", Phoenix, "UTC", "0 6 * * *")]
    [TestCase("every month between the 1st and 31st at 11pm", Phoenix, "UTC", "0 6 1-31 * *")]
    // Differences with minutes
    [TestCase("every day at 9am", Kolkata, "UTC", "30 3 * * *")]
    [TestCase("every hour", Kolkata, "UTC", "30 * * * *")]
    [TestCase("every 10 minutes", Kathmandu, "UTC", "5,15,25,35,45,55 * * * *")]
    [TestCase("every day at 9am", "UTC", Kathmandu, "45 14 * * *")]
    [TestCase("every hour between hours 9 and 17", Kolkata, "UTC", "30 3-11 * * *")]
    // More than a day apart
    [TestCase("every monday at 11:30pm", "Pacific/Niue", "Pacific/Kiritimati", "30 0 * * 3")]
    // The written form stays
    [TestCase("every 15 minutes", NewYork, "UTC", "*/15 * * * *")]
    [TestCase("every 15 minutes", Kathmandu, "UTC", "*/15 * * * *")]
    [TestCase("every minute", Kathmandu, "UTC", "* * * * *")]
    [TestCase("every 6 hours", Phoenix, "America/Anchorage", "0 4,10,16,22 * * *")]
    [TestCase("every 5 minutes between 0 and 30 of each hour", Phoenix, "UTC", "0-30/5 * * * *")]
    [TestCase("every 2 hours between 9am and 1pm on monday", Phoenix, "UTC", "0 16-20/2 * * 1")]
    [TestCase("every weekday at 9am in january", Phoenix, "UTC", "0 16 * 1 1-5")]
    public void Shifts(string phrase, string user, string server, string cron)
    {
        var result = UnixConverting.Accept(phrase, user, server);

        Assert.That(result.Value, Is.EqualTo(cron));
    }

    [TestCase("every month on the 28th at 11pm", Phoenix, "UTC")]
    [TestCase("every month", Chicago, Phoenix)]
    [TestCase("every monday at hours 9,20", Phoenix, "UTC")]
    [TestCase("every monday in january at 11pm", Phoenix, "UTC")]
    [TestCase("every day in january at 11pm", Phoenix, "UTC")]
    [TestCase("every hour on monday", Phoenix, "UTC")]
    [TestCase("every month between the 2nd and 31st at 1am", Kolkata, "UTC")]
    // February 28 would be right only in leap years
    [TestCase("every month on the 29th at 1am", Kolkata, "UTC")]
    public void RefusesDaysThatCannotMove(string phrase, string user, string server) =>
        Assert.That(UnixConverting.Refuse(phrase, user, server), Does.Contain("day").And.Contain("Use only times"));

    [Test]
    public void Refusal_SaysWhichTimeCrossesMidnight()
    {
        Assert.Multiple(() =>
        {
            Assert.That(UnixConverting.Refuse("every month on the 28th at 11pm", Phoenix), Is.EqualTo(
                "11pm in America/Phoenix is 6am the next day on the server (UTC), and Unix cron cannot move these days to the next day. " +
                "Use only times before 5pm, which are on the same day in both places."));
            Assert.That(UnixConverting.Refuse("every month", Chicago, Phoenix), Is.EqualTo(
                "12am in America/Chicago is 11pm the day before on the server (America/Phoenix), and Unix cron cannot move these days to the day before. " +
                "Use only times from 1am on, which are on the same day in both places."));
            Assert.That(UnixConverting.Refuse("every monday at hours 9,20", Phoenix), Is.EqualTo(
                "8pm in America/Phoenix is 3am the next day on the server (UTC), but 9am is still on the same day, and Unix cron cannot do both. " +
                "Use only times before 5pm, which are on the same day in both places."));
            Assert.That(UnixConverting.Refuse("every monday at hours 9,23", "Pacific/Niue", "Pacific/Kiritimati"), Is.EqualTo(
                "9am in Pacific/Niue is 10am the next day on the server (Pacific/Kiritimati), but 11pm is 2 days later, and Unix cron cannot do both."));
            Assert.That(UnixConverting.Refuse("every 15 minutes on monday", Kolkata), Does.EndWith(
                "Use only times from 5:30am on, which are on the same day in both places, and the same minute in every hour."));
        });
    }

    [TestCase("every month on the 28th at 4:59pm", Phoenix, "UTC")]
    [TestCase("every month at 1am", Chicago, Phoenix)]
    [TestCase("every 15 minutes between hours 0 and 16 on monday", Phoenix, "UTC")]
    [TestCase("every hour between hours 6 and 23 on monday", Kolkata, "UTC")]
    public void WhatTheRefusalSuggests_Works(string phrase, string user, string server) => UnixConverting.Accept(phrase, user, server);

    [Test]
    public void MinutesThatSplitAnHour_AreRefused()
    {
        Assert.That(UnixConverting.Refuse("every 15 minutes between hours 9 and 16", Kolkata), Is.EqualTo(
            "The clocks in Asia/Kolkata and on the server (UTC) are 5 hours and 30 minutes apart, so some of these runs fall in a different hour " +
            "than the others on the server, and Unix cron needs the same minutes in every hour. " +
            "It works when every run uses the same minute, for example minute 0 of each hour."));
        UnixConverting.Accept("every hour between hours 9 and 16", Kolkata);

        // One minute is not enough when the day cannot move either, so nothing is suggested.
        Assert.That(UnixConverting.Refuse("every month on the 29th at hours 2,3 at minutes 0,30", Kolkata), Does.EndWith("every hour."));
    }

    [Test]
    public void DifferenceWithSeconds_IsRefused()
    {
        // Liberia was 44 minutes and 30 seconds behind UTC until 1972.
        var message = UnixConverting.Refuse("every day at 9am", "Africa/Monrovia", now: Instant.FromUtc(1960, 1, 5, 12, 0));

        Assert.That(message, Is.EqualTo(
            "The clocks in Africa/Monrovia and on the server (UTC) are 44 minutes and 30 seconds apart, " +
            "and Unix cron can only move a schedule by whole minutes."));
    }

    [Test]
    public void WhatUnixLacks_IsReportedBeforeTheTimeZone() =>
        Assert.That(UnixConverting.Refuse("every month on last day at 11pm", Phoenix), Does.StartWith("Unix cron").And.Not.Contain("5pm"));

    [Test]
    public void SkippedDates_AreNamedInTheUsersZoneAndStaySilentForRanges()
    {
        Assert.That(
            UnixConverting.Accept("every month on the 31st at 9am", Phoenix).Warnings.Select(warning => warning.Message),
            Is.EqualTo(new[] { "There is no 31st in February, April, June, September and November. Those runs are skipped." }));
        Assert.That(UnixConverting.Accept("every month between the 25th and 5th at 9am", Phoenix).Warnings, Is.Empty);
    }

    [Test]
    public void WrappedRange_StaysAWrappedRangeWhenItMoves()
    {
        // Strict refuses such a range in a single month, but relaxed mode moves it
        var schedule = CronScheduleBuilder.Build(PhraseParsing.Accept("every 4 days between the 26th and 4th in january at 11pm"));

        var shifted = CronZoneShifter.Shift(
            schedule, DateTimeZoneProviders.Tzdb[Phoenix], RunZone.OfServer(DateTimeZone.Utc), UnixConverting.Now, CronDialect.Unix);

        Assert.That(
            ((ParseResult<CronSchedule>.Success)shifted).Value.Day,
            Is.EqualTo(new DaysOfMonth(new ValueList([4, 27, 31]), IsWrappedRange: true)));
    }

    [Test]
    public void SameDifference_ChangesNothing()
    {
        var schedule = Compiling.Accept("every month on last day at 11pm in year 2027");

        var shifted = CronZoneShifter.Shift(
            schedule, DateTimeZoneProviders.Tzdb[NewYork], RunZone.OfServer(DateTimeZoneProviders.Tzdb["America/Detroit"]), UnixConverting.Now, CronDialect.Unix);

        Assert.That(((ParseResult<CronSchedule>.Success)shifted).Value, Is.EqualTo(schedule));
    }

    /// <summary>
    /// Relaxed mode keeps the day and the rate. The last columns are the end of the warning, and the real times of day for the user
    /// </summary>
    [TestCase("every month", Chicago, Phoenix, "0 0 1 * *",
        "So 12am moves to 1am. This runs on the 1st of every month at 1am.", "01:00")]
    [TestCase("every month on the 28th at 11pm", Phoenix, "UTC", "0 23 28 * *",
        "So 11pm moves to 4pm. This runs on the 28th of every month at 4pm.", "16:00")]
    [TestCase("every monday at hours 9,20", Phoenix, "UTC", "0 16,23 * * 1",
        "So 8pm moves to 4pm. This runs every Monday at 9am and 4pm.", "09:00", "16:00")]
    [TestCase("every month on the 28th at hours 18,20", Phoenix, "UTC", "0 23 28 * *",
        "So 6pm and 8pm move to 4pm. This runs on the 28th of every month at 4pm.", "16:00")]
    [TestCase("every month on the 1st at 1am", Kolkata, "UTC", "30 0 1 * *",
        "So 1am moves to 6am. This runs on the 1st of every month at 6am.", "06:00")]
    [TestCase("every day in january at 11pm", Phoenix, "UTC", "0 23 * 1 *",
        "So 11pm moves to 4pm. This runs every day in January at 4pm.", "16:00")]
    [TestCase("every month on the 1st at minutes 0,30 at hours 0,8", Kolkata, "UTC", "0,30 0,2 1 * *",
        "So 12am and 12:30am move to the hour that starts at 5:30am. This runs every 30 minutes from 6am to 6:30am and from 8am to 8:30am, on the 1st of every month, " +
        "but always 30 minutes earlier, for example at 5:30am instead of 6am.", "05:30", "06:00", "07:30", "08:00")]
    // Runs that are not the same minutes in every hour move by whole hours
    [TestCase("every 30 minutes between hours 9 and 10", Kolkata, "UTC", "*/30 3,4 * * *",
        "This runs every 30 minutes from 9am to 10:30am, but always 30 minutes earlier, for example at 8:30am instead of 9am.", "08:30", "09:00", "09:30", "10:00")]
    [TestCase("every monday at hours 9,10 at minutes 0,50", Kathmandu, "UTC", "0,50 3,4 * * 1",
        "but always 15 minutes earlier, for example at 8:45am instead of 9am.", "08:45", "09:35", "09:45", "10:35")]
    // 6 hours are as near as 5, but would run on Saturday at 11:30pm
    [TestCase("every week at minutes 0,30", Kolkata, "UTC", "0,30 19 * * 6",
        "but always 30 minutes later, for example at 12:30am instead of 12am.", "00:30", "01:00")]
    // More than a day apart: Monday in Niue is Tuesday or Wednesday in Kiritimati
    [TestCase("every monday at hours 9,23", "Pacific/Niue", "Pacific/Kiritimati", "0 10,23 * * 2",
        "So 11pm moves to 10pm. This runs every Monday at 9am and 10pm.", "09:00", "22:00")]
    public void NearestMove_RunsAtTheTimesItNames(string phrase, string user, string server, string cron, string message, params string[] times)
    {
        var result = UnixConverting.Accept(phrase, user, server, mode: TranslationMode.Relaxed);
        Assert.That(result.Value, Is.EqualTo(cron));
        Assert.That(result.Warnings.Where(warning => warning.Kind == ParseWarningKind.Adjusted).Select(warning => warning.Message), Has.Some.EndsWith(message));

        // None of these has clocks that change before March 14
        var userZone = DateTimeZoneProviders.Tzdb[user];
        var serverZone = DateTimeZoneProviders.Tzdb[server];
        var runs = new HangfireEngine().Next(cron, serverZone, UnixConverting.Now, 24)
            .Select(run => run.InZoneStrictly(serverZone).ToInstant())
            .Where(run => run < Instant.FromUtc(2027, 3, 14, 0, 0) || user != Chicago)
            .Select(run => run.InZone(userZone).LocalDateTime).ToList();

        Assert.That(runs.Select(run => run.ToString("HH:mm", null)).Distinct().Order(), Is.EqualTo(times));
        Assert.That(runs.Select(run => run.Date).Distinct(), Is.SubsetOf(Compiling.Accept(phrase).FireDates(2027, 2060).Select(LocalDate.FromDateOnly)));
    }

    [Test]
    public void NearestMove_SaysWhy()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Messages("every month on the 28th at 11pm", Phoenix, "UTC"), Is.EqualTo(new[]
            {
                "11pm in America/Phoenix is 6am the next day on the server (UTC), and Unix cron cannot move these days to the next day. " +
                "So 11pm moves to 4pm. This runs on the 28th of every month at 4pm."
            }));
            Assert.That(Messages("every 15 minutes between hours 9 and 16", Kolkata, "UTC"), Is.EqualTo(new[]
            {
                "The clocks in Asia/Kolkata and on the server (UTC) are 5 hours and 30 minutes apart, and Unix cron needs the same minutes in every hour, " +
                "so it can only move these runs by whole hours. " +
                "This runs every 15 minutes from 9am to 4:45pm, but always 30 minutes earlier, for example at 8:30am instead of 9am."
            }));
            // Every warning names what runs in the end
            Assert.That(Messages("every month on last day at 11pm", Phoenix, "UTC"), Is.EqualTo(new[]
            {
                "Unix cron cannot run on the last day of the month. This runs on the 28th of every month at 4pm.",
                "11pm in America/Phoenix is 6am the next day on the server (UTC), and Unix cron cannot move these days to the next day. " +
                "So 11pm moves to 4pm. This runs on the 28th of every month at 4pm."
            }));
        });
    }

    private static IEnumerable<string> Messages(string phrase, string user, string server) =>
        UnixConverting.Accept(phrase, user, server, mode: TranslationMode.Relaxed).Warnings.Select(warning => warning.Message);

    [Test]
    public void DifferenceWithSeconds_IsRoundedToTheNearestMinute()
    {
        var now = Instant.FromUtc(1960, 1, 5, 12, 0);
        var result = UnixConverting.Accept("every day at 9am", "Africa/Monrovia", now: now, mode: TranslationMode.Relaxed);

        Assert.That(result.Value, Is.EqualTo("45 9 * * *"));
        Assert.That(result.Warnings[0], Is.EqualTo(new ParseWarning(
            ParseWarningKind.Adjusted,
            "The clocks in Africa/Monrovia and on the server (UTC) are 44 minutes and 30 seconds apart, and Unix cron can only move a schedule by whole minutes. " +
            "This runs every day at 9am, but always 30 seconds later, for example at 9:00:30am instead of 9am.")));
        Assert.That(
            new LocalDateTime(1960, 1, 6, 9, 45).InUtc().WithZone(DateTimeZoneProviders.Tzdb["Africa/Monrovia"]).TimeOfDay, Is.EqualTo(new LocalTime(9, 0, 30)));
    }

    /// <summary>
    /// April 1 in Berlin is March 31 in UTC. In April, Berlin is two hours ahead, and only one when this is converted.
    /// </summary>
    [Test]
    public void ClockChangeAfterAMoveToAnotherMonth_IsAboutTheUsersDate()
    {
        var result = UnixConverting.Accept("every year on april 1 at 12:30am", "Europe/Berlin");

        Assert.That(result.Value, Is.EqualTo("30 23 31 3 *"));
        Assert.That(result.Warnings, Is.EqualTo(new[]
        {
            new ParseWarning(
                ParseWarningKind.ClockChange,
                "The time difference between Europe/Berlin and the server (UTC) changes. From March 29, 2027 to November 1, 2027 this will run at 1:30am instead of 12:30am.")
        }));
        Assert.That(
            new HangfireEngine().Next(result.Value, DateTimeZone.Utc, UnixConverting.Now, 1)[0].InUtc().WithZone(DateTimeZoneProviders.Tzdb["Europe/Berlin"]).LocalDateTime,
            Is.EqualTo(new LocalDateTime(2027, 4, 1, 1, 30)));
    }

    /// <summary>
    /// The clock change moves the time that runs, which is not the one that the phrase asks for
    /// </summary>
    [Test]
    public void ClockChangeAfterANearestMove_IsAboutTheNewTime()
    {
        var result = UnixConverting.Accept("every month on the 28th at 11pm", NewYork, mode: TranslationMode.Relaxed);

        Assert.That(result.Value, Is.EqualTo("0 23 28 * *"));
        Assert.That(result.Warnings[1], Is.EqualTo(new ParseWarning(
            ParseWarningKind.ClockChange,
            "The time difference between America/New_York and the server (UTC) changes. From March 14, 2027 to November 7, 2027 this will run at 7pm instead of 6pm.")));
        Assert.That(
            new HangfireEngine().Next(result.Value, DateTimeZone.Utc, UnixConverting.Now, 12).Select(run => run.InUtc().WithZone(DateTimeZoneProviders.Tzdb[NewYork]).Hour),
            Is.EqualTo(new[] { 18, 18, 19, 19, 19, 19, 19, 19, 19, 19, 18, 18 }));
    }

    /// <summary>
    /// The difference of 44 minutes and 30 seconds stays on the day, but 45 minutes would not
    /// </summary>
    [Test]
    public void RoundedDifferenceThatWouldCrossMidnight_IsRoundedTheOtherWay()
    {
        var result = UnixConverting.Accept(
            "every month on the 28th at 11:15pm", "Africa/Monrovia", now: Instant.FromUtc(1960, 1, 5, 12, 0), mode: TranslationMode.Relaxed);

        Assert.That(result.Value, Is.EqualTo("59 23 28 * *"));
        Assert.That(result.Warnings[0].Message, Does.EndWith("but always 30 seconds earlier, for example at 11:14:30pm instead of 11:15pm."));
    }

    /// <summary>
    /// Zones of which the clocks differ by a part of a minute, in both directions, and every time of day
    /// </summary>
    [Test]
    [ByHand]
    public void NoDifference_Throws([Values("every month on the 28th", "every monday", "every month", "every year", "every day")] string days)
    {
        var schedule = Compiling.Accept(days);
        foreach (var seconds in new[] { 1, 30, 2670, 19830, 64799 })
        {
            var (west, east) = (DateTimeZone.ForOffset(Offset.FromSeconds(-seconds)), DateTimeZone.ForOffset(Offset.FromSeconds(seconds)));

            // Every time of day for one of the zones, and a second one for most
            Parallel.For(0, 24 * 60, minute =>
            {
                var hours = new ValueList(minute % 3 == 0 ? [minute / 60] : [minute / 60, 12]);
                var minutes = new ValueList(minute % 2 == 0 ? [minute % 60] : [minute % 60, 17]);
                var atThatTime = schedule with { Hours = hours, Minutes = minutes };
                foreach (var (from, to) in new[] { (west, DateTimeZone.Utc), (east, DateTimeZone.Utc), (west, east), (east, west) })
                {
                    CronZoneShifter.ShiftToNearest(atThatTime, from, RunZone.OfServer(to), UnixConverting.Now, CronDialect.Unix);
                }
            });
        }
    }

    /// <summary>
    /// A last day is the 1st on the server. A weekday inside dates moves only where both day fields match.
    /// </summary>
    [Test]
    public void DayRulesOfRelaxedMode_MoveExactlyWhereCronCan()
    {
        Assert.Multiple(() =>
        {
            Check(new LastDay(0), CronDialect.Quartz, new DaysOfMonth(new ValueList([1])));
            Check(new DaysAndLastDay([15]), CronDialect.Quartz, new DaysOfMonth(new ValueList([1, 16])));
            Check(
                new WeekdaysOnDates(new DaysOfMonth(new Step(1, 7, 1)), [DayOfWeek.Monday]), CronDialect.NCrontab,
                new WeekdaysOnDates(new DaysOfMonth(new ValueList([2, 3, 4, 5, 6, 7, 8])), [DayOfWeek.Tuesday]));
        });

        static void Check(DayRule day, CronDialect dialect, DayRule expected)
        {
            var schedule = Compiling.Accept("every day at 11pm") with { Day = day };
            var moved = CronZoneShifter.ShiftToNearest(
                schedule, DateTimeZoneProviders.Tzdb[Phoenix], RunZone.OfServer(DateTimeZone.Utc), UnixConverting.Now, dialect);

            Assert.That(moved.Problems, Is.Empty);
            Assert.That(moved.OnServer.Day, Is.EqualTo(expected));
        }
    }

    /// <summary>
    /// Rules that cron cannot move keep their days
    /// </summary>
    [Test]
    public void DayRulesOfRelaxedMode_KeepTheirDay()
    {
        DayRule[] rules =
        [
            new WeekdaysInWeeks([1, 3], [DayOfWeek.Monday]), new WeekdaysOnDates(new DaysOfMonth(new Step(1, 7, 1)), [DayOfWeek.Monday]),
            new LastWeekday(), new LastDayOfWeek(DayOfWeek.Friday), new NthWeekday(DayOfWeek.Friday, 2)
        ];
        foreach (var rule in rules)
        {
            var schedule = Compiling.Accept("every day at 11pm") with { Day = rule };
            var moved = CronZoneShifter.ShiftToNearest(
                schedule, DateTimeZoneProviders.Tzdb[Phoenix], RunZone.OfServer(DateTimeZone.Utc), UnixConverting.Now, CronDialect.Quartz);

            Assert.That(moved.OnServer, Is.EqualTo(schedule with { Hours = new ValueList([23]) }));
            Assert.That(moved.ForUser, Is.EqualTo(schedule with { Hours = new ValueList([16]) }));
            Assert.That(moved.Problems, Has.Count.EqualTo(1));
        }
    }
}
