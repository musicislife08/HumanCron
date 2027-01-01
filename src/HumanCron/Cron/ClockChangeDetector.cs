using HumanCron.Models;
using HumanCron.Utilities;
using NodaTime;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Warns when the difference between the user's zone and the server's zone changes within a year. Text without
/// a zone then runs at another time than the user asked for.
/// </summary>
internal static class ClockChangeDetector
{
    private static readonly NodaTime.Duration OneYear = NodaTime.Duration.FromDays(365);

    /// <param name="schedule">The schedule in the user's zone</param>
    /// <param name="user">The user's zone</param>
    /// <param name="server">The server's zone</param>
    /// <param name="now">When the phrase is converted</param>
    public static ParseWarning? Detect(CronSchedule schedule, DateTimeZone user, DateTimeZone server, Instant now)
    {
        var usedDifference = ZoneDifference.InSeconds(user, server, now);
        for (var next = NextClockChange(user, server, now); next is { } start && start < now + OneYear; next = NextClockChange(user, server, start))
        {
            var change = TimeSpan.FromSeconds(usedDifference - ZoneDifference.InSeconds(user, server, start));
            var end = NextClockChange(user, server, start) ?? Instant.MaxValue;

            // New York and Chicago change their clocks an hour apart, which is not worth a warning.
            if (change != TimeSpan.Zero && end - start >= NodaTime.Duration.FromDays(1) &&
                MovesRuns(schedule, change) && RunsBetween(schedule, start.InZone(user).Date, Instant.Min(end, start + OneYear).InZone(user).Date))
            {
                return new ParseWarning(ParseWarningKind.ClockChange, Describe(schedule, user, server, start, change));
            }
        }

        return null;
    }

    private static Instant? NextClockChange(DateTimeZone user, DateTimeZone server, Instant after)
    {
        var ends = new[] { user, server }.Select(zone => zone.GetZoneInterval(after))
            .Where(interval => interval.HasEnd).Select(interval => interval.End).ToList();
        return ends.Count == 0 ? null : ends.Min();
    }

    /// <summary>
    /// False when the moved runs are the same runs: every hour stays every hour when the clocks move by an hour
    /// </summary>
    private static bool MovesRuns(CronSchedule schedule, TimeSpan change)
    {
        if (change.Seconds != 0 || !schedule.RunsEveryDay)
        {
            return true;
        }

        var times = (from hour in schedule.Hours.Values(0, 23) from minute in schedule.Minutes.Values(0, 59) select new TimeOnly(hour, minute)).ToHashSet();
        return !times.All(time => times.Contains(time.Add(change)));
    }

    /// <summary>
    /// Whether it runs on a date of the period in any year. Clocks change on other dates each year, so a week
    /// on both sides counts too.
    /// </summary>
    private static bool RunsBetween(CronSchedule schedule, LocalDate first, LocalDate last)
    {
        HashSet<AnnualDate> dates = [];
        for (var date = first.PlusWeeks(-1); date <= last.PlusWeeks(1); date = date.PlusDays(1))
        {
            dates.Add(new AnnualDate(date.Month, date.Day));
        }

        // February 29 belongs to every period around it, also when this year does not have it.
        if (dates.Contains(new AnnualDate(2, 28)))
        {
            dates.Add(new AnnualDate(2, 29));
        }

        return schedule.SampleDates().Any(date => dates.Contains(new AnnualDate(date.Month, date.Day)));
    }

    private static string Describe(CronSchedule schedule, DateTimeZone user, DateTimeZone server, Instant start, TimeSpan change)
    {
        var hours = schedule.Hours.Values(0, 23);
        var minutes = schedule.Minutes.Values(0, 59);
        var seconds = schedule.Seconds.Values(0, 59);
        var oldTime = new TimeOnly(hours[0], minutes[0], seconds[0]);
        var newTime = ShiftedTime.Create(oldTime, change);

        var times = $"at {PhraseText.Time(newTime.Shifted)}{(newTime.Days == 0 ? "" : $" {PhraseText.OtherDay(newTime.Days)}")} instead of {PhraseText.Time(oldTime)}";
        var runsOnceADay = hours.Count * minutes.Count * seconds.Count == 1;
        var direction = change > TimeSpan.Zero ? "later" : "earlier";
        var date = start.InZone(user).Date.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture);

        return $"On {date}, the time difference between {user.Id} and the server ({server.Id}) changes. From then on, this will run " +
               (runsOnceADay ? times : $"{PhraseText.Duration(change)} {direction}, for example {times}") +
               ". Convert the phrase again after that date to correct it.";
    }
}
