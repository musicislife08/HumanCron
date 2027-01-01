using HumanCron.Cron.Days;
using HumanCron.Models.Internal;
using NodaTime;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Explains why an interval does not fit cron, and finds the wording that comes closest
/// </summary>
internal static class IntervalAdvice
{
    private const string Same = "Use";
    private const string Restarts = "If that is fine, use";
    private const string Closest = "The closest it can run is";

    private const double DaysPerYear = 365.2425;

    /// <summary>A step that restarts may run this many times as often as asked, otherwise it is misleading</summary>
    private const double LargestStepRatio = 1.5;

    /// <summary>A different interval further away than this is not what anyone meant</summary>
    private const double LargestIntervalRatio = 2;

    /// <summary>Every interval cron can run exactly</summary>
    private static readonly IReadOnlyList<ScheduleSpec> EvenIntervals =
        (from unit in Enum.GetValues<IntervalUnit>()
            from interval in Enumerable.Range(1, 30)
            let spec = new ScheduleSpec { Interval = interval, Unit = unit, TimeZone = DateTimeZone.Utc }
            where CompileRules.IsEven(spec) && !CountsWholeLargerUnits(spec)
            select spec).ToList();

    public static CompileRefusal Refuse(ScheduleSpec spec)
    {
        var simplest = InLargestUnit(spec);
        var isSame = CompileRules.IsEven(simplest);
        var reason = (isSame ? spec : simplest).Unit switch
        {
            IntervalUnit.Seconds => "it starts counting again each minute",
            IntervalUnit.Minutes => "it starts counting again each hour",
            IntervalUnit.Hours => "it starts counting again each day",
            IntervalUnit.Days => "it starts counting again each month",
            IntervalUnit.Weeks => "it cannot skip weeks",
            IntervalUnit.Months => "it starts counting again each year",
            _ => "it cannot skip years"
        };
        var problem = $"This scheduler cannot run something {PhraseWriter.Interval(spec)}, because {reason}.";

        if (isSame)
        {
            return new CompileRefusal(problem, Same, [WithInterval(spec, simplest)]);
        }

        if (simplest.Unit == IntervalUnit.Weeks)
        {
            return new CompileRefusal(problem, Closest, WeeksAlternative(simplest));
        }

        return RunsAboutAsOften(simplest)
            ? new CompileRefusal(problem, Restarts, StepAlternative(simplest))
            : new CompileRefusal(problem, Closest, ClosestInterval(simplest, EvenIntervals));
    }

    /// <summary>
    /// 120 minutes is 2 hours, 14 days is 2 weeks
    /// </summary>
    private static ScheduleSpec InLargestUnit(ScheduleSpec spec)
    {
        while (CountsWholeLargerUnits(spec))
        {
            spec = WithInterval(spec, spec with
            {
                Interval = spec.Interval / CountInLargerUnit(spec.Unit)!.Value,
                Unit = spec.Unit == IntervalUnit.Months ? IntervalUnit.Years : spec.Unit + 1
            });
        }

        return spec;
    }

    private static bool CountsWholeLargerUnits(ScheduleSpec spec) =>
        CountInLargerUnit(spec.Unit) is { } count && spec.Interval % count == 0;

    private static int? CountInLargerUnit(IntervalUnit unit) => unit switch
    {
        IntervalUnit.Seconds or IntervalUnit.Minutes => 60,
        IntervalUnit.Hours => 24,
        IntervalUnit.Days => 7,
        IntervalUnit.Months => 12,
        _ => null // weeks do not fit months evenly
    };

    /// <summary>
    /// Whether cron's own step, which restarts in every hour, day, month or year, is close to the interval
    /// </summary>
    private static bool RunsAboutAsOften(ScheduleSpec spec)
    {
        int? size = spec.Unit switch
        {
            IntervalUnit.Minutes => 60,
            IntervalUnit.Hours => 24,
            IntervalUnit.Days => 31,
            IntervalUnit.Months => 12,
            _ => null // no phrase steps through seconds
        };

        return size is { } values && spec.Interval < values &&
               Math.Ceiling((double)values / spec.Interval) * spec.Interval / values <= LargestStepRatio;
    }

    /// <summary>
    /// The range wording, which says that the count restarts. A time becomes the first value of the range.
    /// Nothing when the phrase already chooses minutes, hours or days, because those would be lost.
    /// </summary>
    private static IReadOnlyList<ScheduleSpec> StepAlternative(ScheduleSpec spec)
    {
        var interval = spec.Interval;
        var hasDay = DayRuleReader.OfMonth(spec).Count > 0;
        var time = spec.TimeOfDay ?? TimeOnly.MinValue;

        return spec switch
        {
            { Unit: IntervalUnit.Minutes, MinuteList: null, MinuteStart: null } =>
                [spec with { TimeOfDay = null, MinuteStart = time.Minute % interval, MinuteEnd = 59, MinuteStep = interval }],
            { Unit: IntervalUnit.Hours, HourList: null, HourStart: null } =>
            [
                spec with
                {
                    TimeOfDay = null, HourStart = time.Hour % interval, HourEnd = 23, HourStep = interval,
                    MinuteList = time.Minute == 0 ? spec.MinuteList : [time.Minute]
                }
            ],
            { Unit: IntervalUnit.Days } when !hasDay && DayRuleReader.OfWeek(spec).Count == 0 =>
                [spec with { DayStart = 1, DayEnd = 31, DayStep = interval }],
            { Unit: IntervalUnit.Months } =>
            [
                spec with
                {
                    Interval = 1,
                    Month = new MonthSpecifier.List(new Step(1, null, interval).Values(1, 12)),
                    DayOfMonth = hasDay ? spec.DayOfMonth : 1
                }
            ],
            _ => []
        };
    }

    /// <summary>
    /// Cron has no weeks. Two and three weeks become two days of the month, longer intervals become months.
    /// </summary>
    private static IReadOnlyList<ScheduleSpec> WeeksAlternative(ScheduleSpec spec)
    {
        var weekdays = DayRuleReader.OfWeek(spec);
        if (spec.Interval < 4)
        {
            return weekdays.Count == 0
                ? [spec with { Interval = 1, Unit = IntervalUnit.Months, DayOfMonth = 1, DayList = [1, 1 + spec.Interval * 7] }]
                : [];
        }

        var closest = ClosestInterval(spec, EvenIntervals.Where(even => even.Unit is IntervalUnit.Months or IntervalUnit.Years));
        return weekdays switch
        {
            [] => closest,
            [{ Days: [var weekday] }] => closest.Select(months => months with
            {
                DayOfWeek = weekday, DayOfWeekList = null, DayOfWeekStart = null, DayOfWeekEnd = null, NthOccurrence = 1
            }).ToList(),
            _ => []
        };
    }

    /// <summary>
    /// The candidate with the smallest ratio to the interval. On a tie the one that runs less often.
    /// </summary>
    private static IReadOnlyList<ScheduleSpec> ClosestInterval(ScheduleSpec spec, IEnumerable<ScheduleSpec> candidates)
    {
        var closest = candidates.OrderBy(even => Ratio(spec, even)).ThenByDescending(Days).First();
        return Ratio(spec, closest) <= LargestIntervalRatio ? [WithInterval(spec, closest)] : [];
    }

    private static double Ratio(ScheduleSpec first, ScheduleSpec second) =>
        Math.Max(Days(first), Days(second)) / Math.Min(Days(first), Days(second));

    private static double Days(ScheduleSpec spec) => spec.Interval * spec.Unit switch
    {
        IntervalUnit.Seconds => 1 / 86400d,
        IntervalUnit.Minutes => 1 / 1440d,
        IntervalUnit.Hours => 1 / 24d,
        IntervalUnit.Days => 1,
        IntervalUnit.Weeks => 7,
        IntervalUnit.Months => DaysPerYear / 12,
        _ => DaysPerYear
    };

    /// <summary>
    /// The same schedule at another interval, which also steps through a range of its own unit
    /// </summary>
    private static ScheduleSpec WithInterval(ScheduleSpec spec, ScheduleSpec interval)
    {
        var changed = spec with { Interval = interval.Interval, Unit = interval.Unit };
        return changed switch
        {
            { Interval: 1 } => changed,
            { Unit: IntervalUnit.Minutes, MinuteStart: not null } => changed with { MinuteStep = changed.Interval },
            { Unit: IntervalUnit.Hours, HourStart: not null } => changed with { HourStep = changed.Interval },
            { Unit: IntervalUnit.Days, DayStart: not null } => changed with { DayStep = changed.Interval },
            _ => changed
        };
    }
}
