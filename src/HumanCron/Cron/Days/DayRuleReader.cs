using HumanCron.Models.Internal;
using HumanCron.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron.Days;

/// <summary>
/// Finds the day rules a <see cref="ScheduleSpec"/> states. A valid schedule states at most one.
/// </summary>
internal static class DayRuleReader
{
    /// <summary>
    /// Rules about the day of the month, such as the 15th, the last day or the 3rd Friday
    /// </summary>
    public static IReadOnlyList<DayRule> OfMonth(ScheduleSpec spec)
    {
        List<DayRule> rules = [];

        if (spec.DayList is { Count: > 0 } list)
        {
            rules.Add(new DaysOfMonth(new ValueList(list)));
        }

        if (spec is { DayStart: { } start, DayEnd: { } end })
        {
            rules.Add(start <= end
                ? new DaysOfMonth(new Step(start, end, spec.DayStep ?? 1))
                : new DaysOfMonth(new ValueList(Wrap(start, end, spec.DayStep ?? 1)), IsWrappedRange: true));
        }

        if (spec.LastDayOffset is { } offset)
        {
            rules.Add(new LastDay(offset));
        }

        if (spec.IsLastDay)
        {
            rules.Add(spec.IsNearestWeekday ? new LastWeekday() : new LastDay(0));
        }

        if (spec is { IsLastDayOfWeek: true, DayOfWeek: { } lastWeekday })
        {
            rules.Add(new LastDayOfWeek(lastWeekday));
        }

        if (spec is { NthOccurrence: { } nth, DayOfWeek: { } nthWeekday })
        {
            rules.Add(new NthWeekday(nthWeekday, nth));
        }

        // The parser also sets DayOfMonth to one of the days of a list
        if (spec.DayOfMonth is { } day && spec.DayList?.Contains(day) != true)
        {
            rules.Add(spec is { IsNearestWeekday: true, IsLastDay: false }
                ? new NearestWeekday(day)
                : new DaysOfMonth(new ValueList([day])));
        }

        return rules;
    }

    /// <summary>
    /// Rules about every week, such as Mondays or weekdays
    /// </summary>
    public static IReadOnlyList<DaysOfWeek> OfWeek(ScheduleSpec spec)
    {
        List<DaysOfWeek> rules = [];

        if (spec is { DayOfWeek: { } day, IsLastDayOfWeek: false, NthOccurrence: null })
        {
            rules.Add(new DaysOfWeek([day]));
        }

        if (spec.DayPattern is { } pattern)
        {
            rules.Add(pattern == DayPattern.Weekdays
                ? Between(DayOfWeek.Monday, DayOfWeek.Friday)
                : Between(DayOfWeek.Saturday, DayOfWeek.Sunday));
        }

        if (spec.DayOfWeekList is { Count: > 0 } list)
        {
            rules.Add(new DaysOfWeek(list.Distinct().Order().ToList()));
        }

        if (spec is { DayOfWeekStart: { } start, DayOfWeekEnd: { } end })
        {
            rules.Add(Between(start, end));
        }

        return rules;
    }

    private static DaysOfWeek Between(DayOfWeek start, DayOfWeek end) =>
        new(RangeValues.Expand((int)start, (int)end, 1, 7).Select(day => (DayOfWeek)day).ToList());

    /// <summary>
    /// The 25th to the 5th is 1 to 5 and 25 to 31
    /// </summary>
    private static IReadOnlyList<int> Wrap(int start, int end, int step) =>
        RangeValues.Expand(start - 1, end - 1, step, 31).Select(day => day + 1).ToList();
}
