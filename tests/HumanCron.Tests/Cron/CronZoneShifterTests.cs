using HumanCron.Models;
using HumanCron.Cron;
using HumanCron.Cron.Days;
using HumanCron.Tests.Converters;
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
    // The 31st would become the 30th, which April also has
    [TestCase("every month on the 31st at 1am", Kolkata, "UTC")]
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
        Assert.That(UnixConverting.Refuse("every month on the 31st at hours 2,3 at minutes 0,30", Kolkata), Does.EndWith("every hour."));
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
        var schedule = Compiling.Accept("every 4 days between the 26th and 4th in january at 11pm");

        var shifted = CronZoneShifter.Shift(
            schedule, DateTimeZoneProviders.Tzdb[Phoenix], DateTimeZone.Utc, UnixConverting.Now, CronDialect.Unix);

        Assert.That(
            ((ParseResult<CronSchedule>.Success)shifted).Value.Day,
            Is.EqualTo(new DaysOfMonth(new ValueList([4, 27, 31]), IsWrappedRange: true)));
    }

    [Test]
    public void SameDifference_ChangesNothing()
    {
        var schedule = Compiling.Accept("every month on last day at 11pm in year 2027");

        var shifted = CronZoneShifter.Shift(
            schedule, DateTimeZoneProviders.Tzdb[NewYork], DateTimeZoneProviders.Tzdb["America/Detroit"], UnixConverting.Now, CronDialect.Unix);

        Assert.That(((ParseResult<CronSchedule>.Success)shifted).Value, Is.EqualTo(schedule));
    }
}
