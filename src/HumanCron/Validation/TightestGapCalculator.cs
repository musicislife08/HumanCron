using System;
using System.Collections.Generic;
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

    private static bool IsPlainInterval(ScheduleSpec spec) =>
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
