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
/// difference between the zones right now. In strict mode the result runs at the same moments until that difference
/// changes, or there is an error. Relaxed mode takes the nearest moments instead.
/// </summary>
internal static class CronZoneShifter
{
    private const int MinutesPerDay = 24 * 60;

    /// <summary>More times than this are named by their first and last</summary>
    private const int LongestTimeList = 6;

    /// <param name="schedule">The schedule in the user's zone</param>
    /// <param name="from">The user's zone</param>
    /// <param name="to">The server's zone</param>
    /// <param name="now">When the phrase is converted</param>
    /// <param name="target">The scheduler, for messages</param>
    public static ParseResult<CronSchedule> Shift(CronSchedule schedule, DateTimeZone from, DateTimeZone to, Instant now, CronDialect target)
    {
        var difference = TimeSpan.FromSeconds(ZoneDifference.InSeconds(from, to, now));
        if (MoveExactly(schedule, difference) is { } moved)
        {
            return new ParseResult<CronSchedule>.Success(moved);
        }

        if (difference.Seconds != 0)
        {
            return Refuse(DescribeSeconds(difference, from, to, target));
        }

        // Cron runs every chosen minute in every chosen hour, so the moved times must still form such a grid.
        var times = ShiftTimes(schedule, difference);
        if (!FormsGrid(times.Select(time => time.Shifted)))
        {
            var firstMinute = schedule.Minutes.Values(0, 59)[0];
            var oneMinute = schedule with { Minutes = new ValueList([firstMinute]) };
            return Refuse(
                $"{DescribeDistance(difference, from, to)}, so some of these runs fall in a different hour than the others on the server, " +
                $"and {target.Name} needs the same minutes in every hour." +
                (MoveExactly(oneMinute, difference) is not null
                    ? $" It works when every run uses the same minute, for example minute {firstMinute} of each hour."
                    : ""));
        }

        return Refuse($"{DescribeMidnight(times, from, to, target)}{SuggestTimes(times, difference)}");
    }

    /// <summary>
    /// Moves a schedule exactly where cron can, and otherwise to the nearest times. The day comes before the time: runs that
    /// would be on another day move to the first or last hour of their own day on the server.
    /// </summary>
    /// <param name="schedule">The schedule in the user's zone</param>
    /// <param name="from">The user's zone</param>
    /// <param name="to">The server's zone</param>
    /// <param name="now">When the phrase is converted</param>
    /// <param name="target">The scheduler, for messages</param>
    public static MovedSchedule ShiftToNearest(CronSchedule schedule, DateTimeZone from, DateTimeZone to, Instant now, CronDialect target)
    {
        var difference = TimeSpan.FromSeconds(ZoneDifference.InSeconds(from, to, now));
        if (MoveExactly(schedule, difference) is { } exact)
        {
            return new MovedSchedule(exact, schedule, TimeSpan.Zero, []);
        }

        var minutes = RoundTo(TimeSpan.FromMinutes(1), difference);
        var rounding = minutes == difference ? null : DescribeSeconds(difference, from, to, target);
        if ((MoveExactly(schedule, minutes) ?? KeepDay(schedule, minutes)?.OnServer) is null)
        {
            rounding = $"{DescribeDistance(difference, from, to)}, and {target.Name} needs the same minutes in every hour, so it can only move these runs by whole hours.";
            return MoveByHours(schedule, difference, rounding, from, to, target);
        }

        return MoveNearly(schedule, minutes, difference, rounding, from, to, target);
    }

    /// <summary>
    /// Whole hours keep the minutes of every hour, and with them how often it runs. The nearest number of hours wins unless a run
    /// would then be on another day for the user. Half an hour goes away from zero.
    /// </summary>
    private static MovedSchedule MoveByHours(
        CronSchedule schedule, TimeSpan difference, string rounding, DateTimeZone from, DateTimeZone to, CronDialect target)
    {
        var hour = TimeSpan.FromHours(1);
        var nearest = RoundTo(hour, difference);
        var other = nearest > difference ? nearest - hour : nearest + hour;
        var moves = new[] { nearest, other }.Select(hours => MoveNearly(schedule, hours, difference, rounding, from, to, target)).ToList();

        return moves.Find(KeepsDayOfUser) ?? moves[0];
    }

    private static bool KeepsDayOfUser(MovedSchedule moved) =>
        moved.ForUser.RunsEveryDay || ShiftTimes(moved.ForUser, moved.Late).All(time => time.Days == 0);

    /// <summary>
    /// Moves a schedule by a rounded difference that it can move by, when its runs may keep their day
    /// </summary>
    private static MovedSchedule MoveNearly(
        CronSchedule schedule, TimeSpan move, TimeSpan difference, string? rounding, DateTimeZone from, DateTimeZone to, CronDialect target)
    {
        var late = move - difference;
        if (MoveExactly(schedule, move) is { } moved)
        {
            return new MovedSchedule(moved, schedule, late, [.. new[] { rounding }.OfType<string>()]);
        }

        var kept = KeepDay(schedule, move)
                   ?? throw new InvalidOperationException("Times that move by whole hours stay the same minutes in every hour.");
        var midnight = $"{DescribeMidnight(ShiftTimes(schedule, difference), from, to, target)} {DescribeMoves(kept.Moves, late)}";
        return new MovedSchedule(kept.OnServer, kept.ForUser, late + kept.Late, [.. new[] { rounding, midnight }.OfType<string>()]);
    }

    /// <summary>
    /// The schedule on the server, or null when cron cannot say it
    /// </summary>
    private static CronSchedule? MoveExactly(CronSchedule schedule, TimeSpan difference)
    {
        if (difference == TimeSpan.Zero)
        {
            return schedule;
        }

        var times = ShiftTimes(schedule, difference);
        return difference.Seconds == 0 && FormsGrid(times.Select(time => time.Shifted)) && MoveDay(schedule, times) is { } day
            ? WithTimes(schedule, times.Select(time => time.Shifted)) with { Day = day }
            : null;
    }

    /// <summary>
    /// Keeps the day, and moves the times that would leave it to its first or last hour on the server. Null when the times
    /// are then not the same minutes in every hour.
    /// </summary>
    private static KeptDay? KeepDay(CronSchedule schedule, TimeSpan move)
    {
        // Zones can be more than a day apart. Then the day that is right for most runs is another one on the server.
        var times = ShiftTimes(schedule, move);
        var distance = times.MinBy(time => Math.Abs(time.Days))!.Days;
        var movedDay = distance == 0 ? null : MoveDayBy(schedule, distance);
        distance = movedDay is null ? 0 : distance;

        var moves = times.Select(time =>
        {
            var hour = time.Days == distance ? time.Shifted.Hour : time.Days > distance ? 23 : 0;
            var onServer = new TimeOnly(hour, time.Shifted.Minute);
            var forUser = ShiftedTime.Create(onServer, -move);
            return new KeptTime(time.Original, onServer, forUser.Shifted, forUser.Days + distance);
        }).ToList();
        if (!FormsGrid(moves.Select(time => time.OnServer)) || !FormsGrid(moves.Select(time => time.ForUser)) ||
            moves.Select(time => time.Days).Distinct().Count() > 1)
        {
            return null;
        }

        return new KeptDay(
            WithTimes(schedule, moves.Select(time => time.OnServer)) with { Day = movedDay ?? schedule.Day },
            WithTimes(schedule, moves.Select(time => time.ForUser)),
            TimeSpan.FromDays(moves[0].Days),
            moves);
    }

    private static List<ShiftedTime> ShiftTimes(CronSchedule schedule, TimeSpan difference) =>
        (from hour in schedule.Hours.Values(0, 23)
            from minute in schedule.Minutes.Values(0, 59)
            select ShiftedTime.Create(new TimeOnly(hour, minute), difference)).ToList();

    private static bool FormsGrid(IEnumerable<TimeOnly> times)
    {
        var distinct = times.Distinct().ToList();
        return Hours(distinct).Count * Minutes(distinct).Count == distinct.Count;
    }

    private static CronSchedule WithTimes(CronSchedule schedule, IEnumerable<TimeOnly> times)
    {
        var all = times.ToList();
        return schedule with
        {
            Hours = Move(schedule.Hours, schedule.Hours.Values(0, 23), Hours(all), 23),
            Minutes = Move(schedule.Minutes, schedule.Minutes.Values(0, 59), Minutes(all), 59)
        };
    }

    private static List<int> Hours(IEnumerable<TimeOnly> times) => times.Select(time => time.Hour).Distinct().Order().ToList();

    private static List<int> Minutes(IEnumerable<TimeOnly> times) => times.Select(time => time.Minute).Distinct().Order().ToList();

    /// <summary>
    /// The nearest whole number of units. Half a unit goes away from zero.
    /// </summary>
    private static TimeSpan RoundTo(TimeSpan unit, TimeSpan difference) => unit * Math.Round(difference / unit, MidpointRounding.AwayFromZero);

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

        return allMoveAlike ? MoveDayBy(schedule, distance) : null;
    }

    /// <summary>
    /// The day rule for runs that all move to another day, or null when no rule is right in every month
    /// </summary>
    private static DayRule? MoveDayBy(CronSchedule schedule, int distance) => schedule.Day switch
    {
        DaysOfWeek weekdays when schedule.Year is null && schedule.Months.Values(1, 12).Count == 12 =>
            new DaysOfWeek(weekdays.Days.Select(day => (DayOfWeek)(((int)day + distance + 7) % 7)).Order().ToList()),
        DaysOfMonth days => MoveDaysOfMonth(schedule, days, distance),
        _ => null
    };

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

    private static string DescribeDistance(TimeSpan difference, DateTimeZone from, DateTimeZone to) =>
        $"The clocks in {from.Id} and on the server ({to.Id}) are {PhraseText.Duration(difference)} apart";

    private static string DescribeSeconds(TimeSpan difference, DateTimeZone from, DateTimeZone to, CronDialect target) =>
        $"{DescribeDistance(difference, from, to)}, and {target.Name} can only move a schedule by whole minutes.";

    private static string DescribeMidnight(IReadOnlyList<ShiftedTime> times, DateTimeZone from, DateTimeZone to, CronDialect target)
    {
        var crossing = times.First(time => time.Days != 0);
        var otherDay = PhraseText.OtherDay(crossing.Days);
        var problem = $"{PhraseText.Time(crossing.Original)} in {from.Id} is {crossing.Name} on the server ({to.Id})";
        var reason = times.FirstOrDefault(time => time.Days != crossing.Days) is { } other
            ? $"but {PhraseText.Time(other.Original)} is {(other.Days == 0 ? "still on the same day" : PhraseText.OtherDay(other.Days))}, and {target.Name} cannot do both."
            : $"and {target.Name} cannot move these days to {otherDay}.";

        return $"{problem}, {reason}";
    }

    /// <summary>
    /// "So 11pm moves to 4pm." in the user's time
    /// </summary>
    private static string DescribeMoves(IReadOnlyList<KeptTime> times, TimeSpan late)
    {
        var moved = times.Where(time => time.Changes).ToList();
        var originals = moved.Select(time => PhraseText.Time(time.Original)).ToList();
        var results = moved.Select(time => ShiftedTime.Create(time.ForUser, late + TimeSpan.FromDays(time.Days)).Name).Distinct().ToList();
        var which = originals.Count <= LongestTimeList ? PhraseText.JoinWithAnd(originals) : $"every run from {originals[0]} to {originals[^1]}";

        var move = originals.Count is > 1 and <= LongestTimeList ? "move" : "moves";

        return $"So {which} {move} to {(results.Count == 1 ? "" : "the hour that starts at ")}{results[0]}.";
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
