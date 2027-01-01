using HumanCron.Models;
using HumanCron.Utilities;
using NodaTime;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Warns when text without a time zone will run at another time than the user asked for, because the difference
/// between the user's zone and the server's zone changes
/// </summary>
internal static class ClockChangeDetector
{
    /// <summary>
    /// Clocks change on other dates each year. The calendar repeats after 28 years, so every date that is ever
    /// affected is affected within them.
    /// </summary>
    private static readonly NodaTime.Duration Calendar = NodaTime.Duration.FromDays(28 * 365 + 7);

    private static readonly NodaTime.Duration OneYear = NodaTime.Duration.FromDays(365);

    /// <summary>The most days that a delay can move a run. It is a little more than a day when the zones are.</summary>
    private const int LongestDelay = 2;

    /// <param name="schedule">The schedule in the user's zone</param>
    /// <param name="user">The user's zone</param>
    /// <param name="server">The server's zone</param>
    /// <param name="now">When the phrase is converted</param>
    /// <param name="late">How much later than that every run is, as long as the difference stays the same</param>
    public static ParseWarning? Detect(CronSchedule schedule, DateTimeZone user, DateTimeZone server, Instant now, TimeSpan late = default)
    {
        var usedDifference = ZoneDifference.InSeconds(user, server, now);
        List<string> changes = [];

        // 28 years have only a few different changes
        Dictionary<TimeSpan, bool> movesRuns = [];
        var endOfYear = Instant.MaxValue;
        foreach (var period in ZoneDifference.Periods(user, server, now, now + Calendar))
        {
            // The first year in which something moves shows the pattern.
            if (period.Start >= endOfYear)
            {
                break;
            }

            // New York and Chicago change their clocks an hour apart, which is not worth a warning.
            var change = TimeSpan.FromSeconds(usedDifference - period.Seconds);
            if (change == TimeSpan.Zero || period.End - period.Start < NodaTime.Duration.FromDays(1) ||
                !(movesRuns.TryGetValue(change, out var moves) ? moves : movesRuns[change] = MovesRuns(schedule, change)) || !RunsDuring(schedule, late, period, user))
            {
                continue;
            }

            if (changes.Count == 0)
            {
                endOfYear = now + OneYear * (Math.Floor((period.Start - now) / OneYear) + 1);
            }

            changes.Add(Describe(schedule, late, period, user, change));
        }

        return changes.Count == 0
            ? null
            : new ParseWarning(
                ParseWarningKind.ClockChange,
                $"The time difference between {user.Id} and the server ({server.Id}) changes. {string.Join(' ', changes)}");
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

    private static bool RunsDuring(CronSchedule schedule, TimeSpan late, DifferencePeriod period, DateTimeZone user)
    {
        var first = period.Start.InZone(user).Date;
        var last = period.End.InZone(user).Date;
        var second = schedule.Seconds.Values(0, 59)[0];
        var delay = late == TimeSpan.Zero ? 0 : LongestDelay;

        return (from day in schedule.FireDates(first.PlusDays(-delay).Year, last.PlusDays(delay).Year)
            let date = LocalDate.FromDateOnly(day)
            where date >= first.PlusDays(-delay) && date <= last.PlusDays(delay)
            from hour in schedule.Hours.Values(0, 23)
            from minute in schedule.Minutes.Values(0, 59)
            let run = (date + new LocalTime(hour, minute, second)).PlusSeconds((long)late.TotalSeconds).InZoneLeniently(user).ToInstant()
            where run >= period.Start && run < period.End
            select run).Any();
    }

    private static string Describe(CronSchedule schedule, TimeSpan late, DifferencePeriod period, DateTimeZone user, TimeSpan change)
    {
        var hours = schedule.Hours.Values(0, 23);
        var minutes = schedule.Minutes.Values(0, 59);
        var seconds = schedule.Seconds.Values(0, 59);
        var firstTime = new TimeOnly(hours[0], minutes[0], seconds[0]);
        var oldTime = ShiftedTime.Create(firstTime, late);
        var newTime = ShiftedTime.Create(firstTime, late + change);

        var times = $"at {newTime.Name} instead of {oldTime.Name}";
        var runsOnceADay = hours.Count * minutes.Count * seconds.Count == 1;
        var direction = change > TimeSpan.Zero ? "later" : "earlier";
        var lastTime = new TimeOnly(hours[^1], minutes[^1], seconds[^1]).Add(late);
        var until = period.End - period.Start < OneYear ? $" to {FirstDateAfter(period.End, lastTime, user)}" : "";

        return $"From {FirstDateAfter(period.Start, lastTime, user)}{until} this will run " +
               (runsOnceADay ? times : $"{PhraseText.Duration(change)} {direction}, for example {times}") + ".";
    }

    /// <summary>
    /// The first date with a run after the clocks change. When they change after the last run of a day, that is
    /// the next day.
    /// </summary>
    private static string FirstDateAfter(Instant clockChange, TimeOnly lastTime, DateTimeZone user)
    {
        var local = clockChange.InZone(user).LocalDateTime;
        var date = local.TimeOfDay > LocalTime.FromTimeOnly(lastTime) ? local.Date.PlusDays(1) : local.Date;
        return date.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture);
    }
}
