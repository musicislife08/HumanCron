using HumanCron.Cron.Days;
using HumanCron.Models.Internal;

namespace HumanCron.Cron;

/// <summary>
/// Converts intervals between units: 120 minutes is 2 hours
/// </summary>
internal static class IntervalUnits
{
    /// <summary>
    /// The same schedule in a larger unit when only that one divides evenly: 120 minutes becomes 2 hours,
    /// 1440 minutes becomes 1 day. Stops at days, because a week would also choose the weekday. When the phrase names one, "every 7 days on monday" is
    /// every Monday.
    /// </summary>
    public static ScheduleSpec Simplify(ScheduleSpec spec)
    {
        if (DayRuleReader.OfWeek(spec).Count > 0 && DayRuleReader.OfMonth(spec).Count == 0 && InLargestUnit(spec) is { Unit: IntervalUnit.Weeks, Interval: 1 } weekly)
        {
            return weekly;
        }

        var larger = spec;
        while (!CompileRules.IsEven(larger) && larger.Unit < IntervalUnit.Days && CountsWholeLargerUnits(larger))
        {
            larger = InNextUnit(larger);
        }

        return CompileRules.IsEven(larger) ? larger : spec;
    }

    /// <summary>
    /// The same schedule in the largest unit: 48 hours is 2 days, 14 days is 2 weeks, 24 months is 2 years
    /// </summary>
    public static ScheduleSpec InLargestUnit(ScheduleSpec spec)
    {
        while (CountsWholeLargerUnits(spec))
        {
            spec = InNextUnit(spec);
        }

        return spec;
    }

    /// <summary>
    /// The same schedule at another interval, which also steps through a range of its own unit
    /// </summary>
    public static ScheduleSpec WithInterval(ScheduleSpec spec, int interval, IntervalUnit unit)
    {
        var changed = spec with { Interval = interval, Unit = unit };
        return changed switch
        {
            { Interval: 1 } => changed,
            { Unit: IntervalUnit.Minutes, MinuteStart: not null } => changed with { MinuteStep = interval },
            { Unit: IntervalUnit.Hours, HourStart: not null } => changed with { HourStep = interval },
            { Unit: IntervalUnit.Days, DayStart: not null } => changed with { DayStep = interval },
            _ => changed
        };
    }

    /// <summary>
    /// Whether the interval is a whole number of the next larger unit. Never when the phrase chooses values of
    /// the smaller unit: "between hours 9 and 17" limits 24 hours, but it makes a day run every hour.
    /// </summary>
    public static bool CountsWholeLargerUnits(ScheduleSpec spec) =>
        CountInLargerUnit(spec.Unit) is { } count && spec.Interval % count == 0 && !ChoosesValuesOfItsUnit(spec);

    private static ScheduleSpec InNextUnit(ScheduleSpec spec) => WithInterval(
        spec,
        spec.Interval / CountInLargerUnit(spec.Unit)!.Value,
        spec.Unit == IntervalUnit.Months ? IntervalUnit.Years : spec.Unit + 1);

    private static int? CountInLargerUnit(IntervalUnit unit) => unit switch
    {
        IntervalUnit.Seconds or IntervalUnit.Minutes => 60,
        IntervalUnit.Hours => 24,
        IntervalUnit.Days => 7,
        IntervalUnit.Months => 12,
        _ => null // weeks do not fit months evenly
    };

    private static bool ChoosesValuesOfItsUnit(ScheduleSpec spec) => spec.Unit switch
    {
        IntervalUnit.Minutes => spec.MinuteStart.HasValue || spec.MinuteList is { Count: > 0 },
        IntervalUnit.Hours => spec.HourStart.HasValue || spec.HourList is { Count: > 0 },
        _ => false
    };
}
