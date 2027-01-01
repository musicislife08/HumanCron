using HumanCron.Cron.Days;
using HumanCron.Models;
using HumanCron.Utilities;
using NodaTime;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Moves a schedule from the user's time zone to the server's, for schedulers that store no zone. Uses the
/// difference between the zones right now. The result runs at the same moments until that difference changes,
/// or there is an error.
/// </summary>
internal static class CronZoneShifter
{
    private const int MinutesPerDay = 24 * 60;

    /// <param name="schedule">The schedule in the user's zone</param>
    /// <param name="from">The user's zone</param>
    /// <param name="to">The server's zone</param>
    /// <param name="now">When the phrase is converted</param>
    /// <param name="target">The scheduler, for messages</param>
    public static ParseResult<CronSchedule> Shift(CronSchedule schedule, DateTimeZone from, DateTimeZone to, Instant now, CronDialect target)
    {
        var difference = TimeSpan.FromSeconds(ZoneDifference.InSeconds(from, to, now));
        if (difference == TimeSpan.Zero)
        {
            return new ParseResult<CronSchedule>.Success(schedule);
        }

        var apart = $"The clocks in {from.Id} and on the server ({to.Id}) are {PhraseText.Duration(difference)} apart";
        if (difference.Seconds != 0)
        {
            return Refuse($"{apart}, and {target.Name} can only move a schedule by whole minutes.");
        }

        var oldHours = schedule.Hours.Values(0, 23);
        var oldMinutes = schedule.Minutes.Values(0, 59);
        var times = (from hour in oldHours from minute in oldMinutes select ShiftedTime.Create(new TimeOnly(hour, minute), difference)).ToList();
        var hours = times.Select(time => time.Shifted.Hour).Distinct().Order().ToList();
        var minutes = times.Select(time => time.Shifted.Minute).Distinct().Order().ToList();

        // Cron runs every chosen minute in every chosen hour, so the moved times must still form such a grid.
        if (hours.Count * minutes.Count != times.Count)
        {
            var oneMinute = schedule with { Minutes = new ValueList([oldMinutes[0]]) };
            return Refuse(
                $"{apart}, so some of these runs fall in a different hour than the others on the server, " +
                $"and {target.Name} needs the same minutes in every hour." +
                (Shift(oneMinute, from, to, now, target) is ParseResult<CronSchedule>.Success
                    ? $" It works when every run uses the same minute, for example minute {oldMinutes[0]} of each hour."
                    : ""));
        }

        return MoveDay(schedule, times) is { } day
            ? new ParseResult<CronSchedule>.Success(schedule with
            {
                Hours = Move(schedule.Hours, oldHours, hours, 23),
                Minutes = Move(schedule.Minutes, oldMinutes, minutes, 59),
                Day = day
            })
            : Refuse(DescribeMidnight(times, difference, from, to, target));
    }

    /// <summary>
    /// The day rule on the server, or null when no rule is right in every month
    /// </summary>
    private static DayRule? MoveDay(CronSchedule schedule, IReadOnlyList<ShiftedTime> times)
    {
        var distance = times[0].Days;
        var allMoveAlike = times.All(time => time.Days == distance);
        if ((allMoveAlike && distance == 0) || schedule.RunsEveryDay)
        {
            return schedule.Day;
        }

        return schedule.Day switch
        {
            _ when !allMoveAlike => null,
            DaysOfWeek weekdays when schedule.Year is null && schedule.Months.Values(1, 12).Count == 12 =>
                new DaysOfWeek(weekdays.Days.Select(day => (DayOfWeek)(((int)day + distance + 7) % 7)).Order().ToList()),
            DaysOfMonth days => MoveDaysOfMonth(schedule, days, distance),
            _ => null
        };
    }

    private static DaysOfMonth? MoveDaysOfMonth(CronSchedule schedule, DaysOfMonth days, int distance)
    {
        var oldDays = days.Days.Values(1, 31);
        var newDays = oldDays.Select(day => day + distance).ToList();
        if (newDays[0] < 1 || newDays[^1] > 31)
        {
            return null;
        }

        // The 28th at 11pm cannot become the 29th, which February rarely has. The 31st at 1am cannot become the
        // 30th, which April has too.
        var moved = days with { Days = Move(days.Days, oldDays, newDays, 31) };
        return (schedule with { Day = moved }).SampleDates().SequenceEqual(schedule.SampleDates().Select(date => date.AddDays(distance)))
            ? moved
            : null;
    }

    /// <summary>
    /// The field with its new values, written the same way where possible: 9-17/2 becomes 11-19/2
    /// </summary>
    private static CronField Move(CronField field, IReadOnlyList<int> oldValues, IReadOnlyList<int> newValues, int max)
    {
        if (newValues.SequenceEqual(oldValues))
        {
            return field;
        }

        var distance = newValues[0] - oldValues[0];
        return field is Step { End: { } end } step && end + distance <= max &&
               newValues.SequenceEqual(oldValues.Select(value => value + distance))
            ? step with { Start = step.Start + distance, End = end + distance }
            : new ValueList(newValues);
    }

    private static string DescribeMidnight(
        IReadOnlyList<ShiftedTime> times, TimeSpan difference, DateTimeZone from, DateTimeZone to, CronDialect target)
    {
        var crossing = times.First(time => time.Days != 0);
        var otherDay = PhraseText.OtherDay(crossing.Days);
        var problem = $"{PhraseText.Time(crossing.Original)} in {from.Id} is {PhraseText.Time(crossing.Shifted)} {otherDay} on the server ({to.Id})";
        var reason = times.FirstOrDefault(time => time.Days != crossing.Days) is { } other
            ? $"but {PhraseText.Time(other.Original)} is {(other.Days == 0 ? "still on the same day" : PhraseText.OtherDay(other.Days))}, and {target.Name} cannot do both."
            : $"and {target.Name} cannot move these days to {otherDay}.";

        return $"{problem}, {reason}{SuggestTimes(times, difference)}";
    }

    /// <summary>
    /// The times that are on the same day in both zones, which always work
    /// </summary>
    private static string SuggestTimes(IReadOnlyList<ShiftedTime> times, TimeSpan difference)
    {
        if (difference.Duration().TotalMinutes >= MinutesPerDay)
        {
            return "";
        }

        var range = difference > TimeSpan.Zero
            ? $"before {PhraseText.Time(TimeOnly.MinValue.Add(-difference))}"
            : $"from {PhraseText.Time(TimeOnly.MinValue.Add(-difference))} on";
        var movesSomeMinutesToAnotherHour = times.Where(time => time.Original.Hour == times[0].Original.Hour)
            .Select(time => time.Shifted.Hour).Distinct().Count() > 1;

        return $" Use only times {range}, which are on the same day in both places" +
               (movesSomeMinutesToAnotherHour ? ", and the same minute in every hour." : ".");
    }

    private static ParseResult<CronSchedule>.Error Refuse(string message) => new(message, ParseErrorReason.NotSupportedByTarget);
}
