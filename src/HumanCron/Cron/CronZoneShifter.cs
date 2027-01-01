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
    /// <param name="to">The zone it runs in</param>
    /// <param name="now">When the phrase is converted</param>
    /// <param name="target">The scheduler, for messages</param>
    public static ParseResult<CronSchedule> Shift(CronSchedule schedule, DateTimeZone from, RunZone to, Instant now, CronDialect target)
    {
        var difference = TimeSpan.FromSeconds(ZoneDifference.InSeconds(from, to.Zone, now));
        if (MoveExactly(schedule, difference, target) is { } moved)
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
                (MoveExactly(oneMinute, difference, target) is not null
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
    /// <param name="to">The zone it runs in</param>
    /// <param name="now">When the phrase is converted</param>
    /// <param name="target">The scheduler, for messages</param>
    public static MovedSchedule ShiftToNearest(CronSchedule schedule, DateTimeZone from, RunZone to, Instant now, CronDialect target)
    {
        var difference = TimeSpan.FromSeconds(ZoneDifference.InSeconds(from, to.Zone, now));
        if (MoveExactly(schedule, difference, target) is { } exact)
        {
            return new MovedSchedule(exact, schedule, TimeSpan.Zero, []);
        }

        // Whole hours keep the minutes of every hour, and with them how often it runs
        return MoveNearly(
                   schedule, TimeSpan.FromMinutes(1), difference, difference.Seconds == 0 ? [] : [DescribeSeconds(difference, from, to, target)], from, to, target)
               ?? MoveNearly(
                   schedule, TimeSpan.FromHours(1), difference,
                   [$"{DescribeDistance(difference, from, to)}, and {target.Name} needs the same minutes in every hour, so it can only move these runs by whole hours."],
                   from, to, target)
               ?? throw new InvalidOperationException("Times that move by whole hours stay the same minutes in every hour.");
    }

    /// <summary>
    /// Moves a schedule by a whole number of minutes or hours near the difference. The nearest one wins unless a run would then be
    /// on another day for the user, or the other one moves all runs alike. Null when neither gives the same minutes in every hour.
    /// </summary>
    private static MovedSchedule? MoveNearly(
        CronSchedule schedule, TimeSpan unit, TimeSpan difference, IReadOnlyList<string> rounding, DateTimeZone from, RunZone to, CronDialect target)
    {
        var nearest = unit * Math.Round(difference / unit, MidpointRounding.AwayFromZero);
        TimeSpan[] moves = nearest == difference ? [nearest] : [nearest, nearest > difference ? nearest - unit : nearest + unit];
        var alike = (
            from move in moves
            let moved = MoveExactly(schedule, move, target)
            where moved is not null
            select new MovedSchedule(moved, schedule, move - difference, rounding)).ToList();
        var kept = (
            from move in moves
            where MoveExactly(schedule, move, target) is null
            let day = KeepDay(schedule, move, target)
            where day is not null
            let late = move - difference
            select new MovedSchedule(
                day.OnServer, day.ForUser, late + day.Late,
                [.. rounding, $"{DescribeMidnight(CrossingTimes(schedule, difference, move), from, to, target)} {DescribeMoves(day.Moves, late)}"])).ToList();

        return alike.Find(KeepsDayOfUser) ?? kept.Find(KeepsDayOfUser) ?? alike.FirstOrDefault() ?? kept.FirstOrDefault();
    }

    private static bool KeepsDayOfUser(MovedSchedule moved) =>
        moved.ForUser.RunsEveryDay || ShiftTimes(moved.ForUser, moved.Late).All(time => time.Days == 0);

    /// <summary>
    /// The times as they are on the server, or as they would be after rounding when only that moves one to another day
    /// </summary>
    private static List<ShiftedTime> CrossingTimes(CronSchedule schedule, TimeSpan difference, TimeSpan move)
    {
        var times = ShiftTimes(schedule, difference);
        return times.Exists(time => time.Days != 0) ? times : ShiftTimes(schedule, move);
    }

    /// <summary>
    /// The schedule on the server, or null when cron cannot say it
    /// </summary>
    private static CronSchedule? MoveExactly(CronSchedule schedule, TimeSpan difference, CronDialect target)
    {
        if (difference == TimeSpan.Zero)
        {
            return schedule;
        }

        var times = ShiftTimes(schedule, difference);
        if (difference.Seconds != 0 || !FormsGrid(times.Select(time => time.Shifted)))
        {
            return null;
        }

        // Runs that are not all on the same other day can only move together when they run every day
        var distance = times[0].Days;
        var onDays = schedule.RunsEveryDay ? schedule
            : times.Exists(time => time.Days != distance) ? null
            : MoveDays(schedule, distance, target);
        return onDays is null ? null : WithTimes(onDays, times.Select(time => time.Shifted));
    }

    /// <summary>
    /// Keeps the day, and moves the times that would leave it to its first or last hour on the server. Null when the times
    /// are then not the same minutes in every hour.
    /// </summary>
    private static KeptDay? KeepDay(CronSchedule schedule, TimeSpan move, CronDialect target)
    {
        // Zones can be more than a day apart. Then the day that is right for most runs is another one on the server.
        var times = ShiftTimes(schedule, move);
        var distance = times.MinBy(time => Math.Abs(time.Days))!.Days;
        var movedDays = MoveDays(schedule, distance, target);
        distance = movedDays is null ? 0 : distance;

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
            WithTimes(movedDays ?? schedule, moves.Select(time => time.OnServer)),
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
    /// The schedule on the days that are so many days later, or null when no cron of this scheduler runs on exactly those
    /// </summary>
    private static CronSchedule? MoveDays(CronSchedule schedule, int distance, CronDialect target)
    {
        if (distance == 0)
        {
            return schedule;
        }

        var dates = schedule.SampleDatesMovedBy(distance).ToList();
        var years = dates.Select(date => date.Year).Distinct().ToList();
        if (years.Count == 0 || (schedule.Year is not null && years.Count > 1))
        {
            return null;
        }

        var inYear = schedule.Year is null ? schedule : schedule with { Year = years[0] };

        // The days as they are written now, when the month does not change. This keeps steps such as 2-16/3.
        CronSchedule? written = schedule.Day switch
        {
            DaysOfWeek weekdays => inYear with { Day = weekdays with { Days = weekdays.Days.Select(day => (DayOfWeek)(((int)day + distance + 7) % 7)).Order().ToList() } },
            DaysOfMonth days when days.Days.Values(1, 31) is var old && old[0] + distance >= 1 && old[^1] + distance <= 31 =>
                inYear with { Day = days with { Days = Move(days.Days, old, old.Select(day => day + distance).ToList(), 31) } },
            _ => null
        };

        return new[] { written }.OfType<CronSchedule>().Concat(ListDays(inYear, dates, target)).FirstOrDefault(moved => moved.SampleDates().SequenceEqual(dates));
    }

    /// <summary>
    /// Every cron chooses months, dates and weekdays. If one runs on exactly these days, then so does one that lists only what
    /// occurs in them. So when none of these does, no cron can.
    /// </summary>
    private static IEnumerable<CronSchedule> ListDays(CronSchedule schedule, IReadOnlyList<DateOnly> days, CronDialect target)
    {
        var months = days.Select(date => date.Month).Distinct().Order().ToList();
        var inMonths = schedule with { Months = months.SequenceEqual(schedule.Months.Values(1, 12)) ? schedule.Months : new ValueList(months) };
        var dates = new DaysOfMonth(new ValueList(days.Select(date => date.Day).Distinct().Order().ToList()));
        var weekdays = days.Select(date => date.DayOfWeek).Distinct().Order().ToList();

        yield return inMonths with { Day = dates };
        yield return inMonths with { Day = new DaysOfWeek(weekdays) };
        if (target.BothDayFieldsMatch)
        {
            yield return inMonths with { Day = new WeekdaysOnDates(dates, weekdays) };
        }

        if (target.HasSpecialDays)
        {
            yield return inMonths with { Day = new LastDay(DateTime.DaysInMonth(days[0].Year, days[0].Month) - days[0].Day) };
        }

        if (target.LastDayInList && days.Where(date => date.Day < DateTime.DaysInMonth(date.Year, date.Month)).Select(date => date.Day).Distinct().Order().ToList() is
                { Count: > 0 } besidesLast)
        {
            yield return inMonths with { Day = new DaysAndLastDay(besidesLast) };
        }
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

    private static string DescribeDistance(TimeSpan difference, DateTimeZone from, RunZone to) =>
        $"The clocks in {from.Id} and {to.Where} are {PhraseText.Duration(difference)} apart";

    private static string DescribeSeconds(TimeSpan difference, DateTimeZone from, RunZone to, CronDialect target) =>
        $"{DescribeDistance(difference, from, to)}, and {target.Name} can only move a schedule by whole minutes.";

    private static string DescribeMidnight(IReadOnlyList<ShiftedTime> times, DateTimeZone from, RunZone to, CronDialect target)
    {
        var crossing = times.First(time => time.Days != 0);
        var otherDay = PhraseText.OtherDay(crossing.Days);
        var problem = $"{PhraseText.Time(crossing.Original)} in {from.Id} is {crossing.Name} {to.Where}";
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
