using HumanCron.Cron.Days;
using HumanCron.Models.Internal;
using HumanCron.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Turns a <see cref="ScheduleSpec"/> that passed <see cref="CompileRules"/> into fields. Parts the phrase
/// leaves open follow cron: minute 0, hour 0, the 1st, January, and Sunday for weeks.
/// </summary>
internal static class CronScheduleBuilder
{
    public static CronSchedule Build(ScheduleSpec spec) => new(
        Seconds(spec), Minutes(spec), Hours(spec), Months(spec), Day(spec), spec.Year);

    private static CronField Seconds(ScheduleSpec spec) =>
        Chosen(spec.SecondList, spec.SecondStart, spec.SecondEnd, spec.SecondStep, 60)
        ?? (spec.Second is { } second ? Single(second) : null)
        ?? (spec.Unit == IntervalUnit.Seconds
            ? Repeating(spec.Interval, 60, spec.TimeOfDay?.Second ?? 0)
            : Single(spec.TimeOfDay?.Second ?? 0));

    private static CronField Minutes(ScheduleSpec spec) =>
        Chosen(spec.MinuteList, spec.MinuteStart, spec.MinuteEnd, spec.MinuteStep, 60)
        ?? spec.Unit switch
        {
            IntervalUnit.Seconds => new AnyValue(),
            IntervalUnit.Minutes => Repeating(spec.Interval, 60, spec.TimeOfDay?.Minute ?? 0),
            _ => Single(spec.TimeOfDay?.Minute ?? 0)
        };

    private static CronField Hours(ScheduleSpec spec) =>
        Chosen(spec.HourList, spec.HourStart, spec.HourEnd, spec.HourStep, 24)
        ?? spec.Unit switch
        {
            IntervalUnit.Seconds or IntervalUnit.Minutes => new AnyValue(),
            IntervalUnit.Hours => Repeating(spec.Interval, 24, spec.TimeOfDay?.Hour ?? 0),
            _ => Single(spec.TimeOfDay?.Hour ?? 0)
        };

    private static CronField Months(ScheduleSpec spec) => spec.Month switch
    {
        MonthSpecifier.Single single => Single(single.Month),
        MonthSpecifier.Range range => new Step(range.Start, range.End, 1),
        MonthSpecifier.List list => new ValueList(list.Months),
        _ => spec switch
        {
            { Unit: IntervalUnit.Years } or { Unit: IntervalUnit.Months, Interval: 12 } => Single(1),
            { Unit: IntervalUnit.Months, Interval: > 1 } => new Step(1, null, spec.Interval),
            _ => new AnyValue()
        }
    };

    private static DayRule Day(ScheduleSpec spec) =>
        DayRuleReader.OfMonth(spec).Concat(DayRuleReader.OfWeek(spec)).FirstOrDefault()
        ?? spec.Unit switch
        {
            IntervalUnit.Weeks => new DaysOfWeek([DayOfWeek.Sunday]),
            IntervalUnit.Months or IntervalUnit.Years => new DaysOfMonth(Single(1)),
            _ => new EveryDay()
        };

    /// <summary>
    /// Values the phrase lists or gives as a range, or null when it does neither
    /// </summary>
    private static CronField? Chosen(IReadOnlyList<int>? list, int? start, int? end, int? step, int size)
    {
        if (list is { Count: > 0 })
        {
            return new ValueList(list);
        }

        return start is { } first && end is { } last
            ? first <= last
                ? new Step(first, last, step ?? 1)
                : new ValueList(RangeValues.Expand(first, last, step ?? 1, size))
            : null;
    }

    /// <summary>
    /// An interval that divides the field evenly, counted so that it includes the given value:
    /// every 6 hours at 2pm is 2, 8, 14 and 20
    /// </summary>
    private static CronField Repeating(int interval, int size, int included)
    {
        var start = included % interval;
        return interval switch
        {
            1 => new AnyValue(),
            _ when interval == size => Single(start),
            _ when start == 0 => new Step(0, null, interval),
            _ => new ValueList(RangeValues.Expand(start, size - 1, interval, size))
        };
    }

    private static ValueList Single(int value) => new([value]);
}
