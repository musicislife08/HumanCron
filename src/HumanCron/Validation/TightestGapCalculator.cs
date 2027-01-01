using System;
using System.Collections.Generic;
using System.Linq;
using HumanCron.Cron;
using HumanCron.Cron.Days;
using HumanCron.Models.Internal;
using HumanCron.Utilities;

namespace HumanCron.Validation;

/// <summary>
/// Computes the tightest possible gap between consecutive firings of a parsed schedule.
/// INTERNAL: Used by NaturalLanguageParser to enforce ScheduleParserOptions.MinInterval.
/// Pessimistic by design: when a shape's true tightest gap can't be pinned down exactly,
/// this returns a value no larger than reality, since underestimating the gap is the safe
/// error direction for a floor (it only over-rejects, never lets a too-fast schedule through).
/// </summary>
internal static class TightestGapCalculator
{
    /// <summary>The years to measure when a schedule does not name its only year</summary>
    private const int FirstYear = 2000;
    private const int LastYear = 2428;

    internal static TimeSpan Calculate(ScheduleSpec spec)
    {
        // Finest unit first: a chosen day, or a coarser list or range, never makes the gap any shorter.
        if (spec.Unit == IntervalUnit.Seconds)
        {
            return TimeSpan.FromSeconds(IntervalGap(spec, 60));
        }

        if (MinuteValues(spec) is { Count: > 0 } minutes)
        {
            return TimeSpan.FromMinutes(SmallestGap(minutes, 60));
        }

        if (spec.Unit == IntervalUnit.Minutes)
        {
            return TimeSpan.FromMinutes(IntervalGap(spec, 60));
        }

        if (HourValues(spec) is { Count: > 0 } hours)
        {
            return TimeSpan.FromHours(SmallestGap(hours, 24));
        }

        if (spec.Unit == IntervalUnit.Hours)
        {
            return TimeSpan.FromHours(IntervalGap(spec, 24));
        }

        // Days count from the 1st again in every month, so "every 2 days in january,february" runs on
        // January 31 and February 1.
        if (IsAtMostDaily(spec) || (spec.Unit == IntervalUnit.Days && !IsPlainInterval(spec)))
        {
            return TimeSpan.FromDays(1);
        }

        // "every year in april,may" runs in each of the months
        if (spec is { Unit: IntervalUnit.Years, Month: MonthSpecifier.List or MonthSpecifier.Range })
        {
            return PlainIntervalGap(1, IntervalUnit.Months);
        }

        return PlainIntervalGap(spec.Interval, spec.Unit);
    }

    /// <summary>
    /// The smallest real gap between two runs of a compiled schedule, measured on the clock. Clock changes do
    /// not count. TimeSpan.MaxValue when it runs at most once.
    /// </summary>
    internal static TimeSpan Calculate(CronSchedule schedule) => Calculate(schedule, RunDays(schedule));

    /// <summary>
    /// The smallest gap between two runs of a schedule that runs only on some of its dates, because it skips weeks or
    /// months. TimeSpan.MaxValue when there is at most one run.
    /// </summary>
    /// <param name="schedule">The times of day</param>
    /// <param name="dates">The dates it really runs on, in order</param>
    internal static TimeSpan Calculate(CronSchedule schedule, IEnumerable<DateOnly> dates) =>
        Calculate(schedule, dates.Select(date => date.DayNumber));

    private static TimeSpan Calculate(CronSchedule schedule, IEnumerable<int> runDays)
    {
        var seconds = schedule.Seconds.Values(0, 59);
        var minutes = schedule.Minutes.Values(0, 59);
        var hours = schedule.Hours.Values(0, 23);

        // A run is followed by the next second, or by the first second of the next minute, and so on up to
        // the first run of the next day.
        var minuteSpan = TimeSpan.FromSeconds(seconds[^1] - seconds[0]);
        var hourSpan = TimeSpan.FromMinutes(minutes[^1] - minutes[0]) + minuteSpan;
        var daySpan = TimeSpan.FromHours(hours[^1] - hours[0]) + hourSpan;

        TimeSpan?[] gaps =
        [
            TimeSpan.FromSeconds(1) * SmallestDifference(seconds),
            TimeSpan.FromMinutes(1) * SmallestDifference(minutes) - minuteSpan,
            TimeSpan.FromHours(1) * SmallestDifference(hours) - hourSpan,
            TimeSpan.FromDays(1) * SmallestDifference(runDays) - daySpan
        ];

        return gaps.Min() ?? TimeSpan.MaxValue;
    }

    /// <summary>
    /// The numbers of the days it runs on. The calendar repeats after 400 years, and the years after that show
    /// the gap from the last run to the first run of the next round.
    /// </summary>
    private static IEnumerable<int> RunDays(CronSchedule schedule)
    {
        var firstYear = schedule.Year ?? FirstYear;
        var lastYear = schedule.Year ?? LastYear;
        var dates = schedule.FireDates(firstYear, lastYear);
        if (schedule.Day is NearestWeekday nearest)
        {
            // Quartz runs the weekday nearest the 31st on the last weekday of shorter months, Hangfire skips
            // them. Counting those runs for every scheduler can only make the gap shorter.
            dates = dates.Union((schedule with { Day = new LastWeekday() }).FireDates(firstYear, lastYear)
                .Where(date => DateTime.DaysInMonth(date.Year, date.Month) < nearest.Day)).Order();
        }

        return dates.Select(date => date.DayNumber);
    }

    /// <summary>
    /// The smallest difference between neighbors in a sorted list, or null when there is only one value
    /// </summary>
    private static int? SmallestDifference(IEnumerable<int> sortedValues)
    {
        int? smallest = null;
        int? previous = null;
        foreach (var value in sortedValues)
        {
            if (value - previous is { } difference && !(difference >= smallest))
            {
                smallest = difference;
                if (difference == 1)
                {
                    break;
                }
            }

            previous = value;
        }

        return smallest;
    }

    private static IReadOnlyList<int>? MinuteValues(ScheduleSpec spec) =>
        spec is { MinuteStart: { } start, MinuteEnd: { } end }
            ? RangeValues.Expand(start, end, spec.MinuteStep ?? 1, 60)
            : spec.MinuteList;

    private static IReadOnlyList<int>? HourValues(ScheduleSpec spec) =>
        spec is { HourStart: { } start, HourEnd: { } end }
            ? RangeValues.Expand(start, end, spec.HourStep ?? 1, 24)
            : spec.HourList;

    /// <summary>
    /// A plain interval is measured as written: it runs exactly that way, or the target refuses it. With
    /// any other clause only cron can run it, and cron counts from 0 again in every minute, hour or day:
    /// "every 45 minutes on monday" runs at :00 and :45, 15 minutes apart.
    /// </summary>
    private static int IntervalGap(ScheduleSpec spec, int cycle) =>
        IsPlainInterval(spec)
            ? spec.Interval
            : Math.Min(spec.Interval, SmallestGap(RangeValues.Expand(0, cycle - 1, spec.Interval, cycle), cycle));

    /// <summary>
    /// Whether the schedule is only an interval, with or without a time to start at
    /// </summary>
    internal static bool IsPlainInterval(ScheduleSpec spec) =>
        spec with { TimeOfDay = null } ==
        new ScheduleSpec { Interval = spec.Interval, Unit = spec.Unit, TimeZone = spec.TimeZone };

    // Day-of-week/day-of-month/weekday constraints can never fire twice on the same
    // calendar day, so 24h is an exact lower bound here, not just a pessimistic guess.
    private static bool IsAtMostDaily(ScheduleSpec spec) =>
        spec.DayOfWeek.HasValue
        || spec.DayPattern.HasValue
        || spec.DayOfWeekList is { Count: > 0 }
        || spec.DayOfWeekStart.HasValue
        || spec.DayOfMonth.HasValue
        || spec.IsLastDay
        || spec.IsLastDayOfWeek
        || spec.IsNearestWeekday
        || spec.NthOccurrence.HasValue
        || spec.DayList is { Count: > 0 }
        || spec.DayStart.HasValue
        || spec.LastDayOffset.HasValue;

    private static TimeSpan PlainIntervalGap(int interval, IntervalUnit unit) => unit switch
    {
        IntervalUnit.Seconds => TimeSpan.FromSeconds(interval),
        IntervalUnit.Minutes => TimeSpan.FromMinutes(interval),
        IntervalUnit.Hours => TimeSpan.FromHours(interval),
        IntervalUnit.Days => TimeSpan.FromDays(interval),
        IntervalUnit.Weeks => TimeSpan.FromDays(interval * 7),
        // Months/years approximate to the shortest possible calendar length (28d/365d) -
        // underestimating is the safe direction for a floor. Only matters above ~4 weeks.
        IntervalUnit.Months => TimeSpan.FromDays(interval * 28),
        IntervalUnit.Years => TimeSpan.FromDays(interval * 365),
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unknown interval unit"),
    };

    /// <summary>
    /// The smallest distance between sorted values, including the one from the last value to the first
    /// value of the next hour or day. A single value repeats once per cycle.
    /// </summary>
    private static int SmallestGap(IReadOnlyList<int> sortedValues, int cycle)
    {
        var smallest = cycle - sortedValues[^1] + sortedValues[0];
        for (var i = 1; i < sortedValues.Count; i++)
        {
            smallest = Math.Min(smallest, sortedValues[i] - sortedValues[i - 1]);
        }

        return smallest;
    }
}
