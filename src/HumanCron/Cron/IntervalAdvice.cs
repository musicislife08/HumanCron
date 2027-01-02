using HumanCron.Cron.Days;
using HumanCron.Models.Internal;
using HumanCron.Utilities;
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
    public const double LargestStepRatio = 1.5;

    /// <summary>A different interval further away than this is not what anyone meant</summary>
    private const double LargestIntervalRatio = 2;

    /// <summary>Every interval cron can run exactly</summary>
    public static readonly IReadOnlyList<ScheduleSpec> EvenIntervals =
        (from unit in Enum.GetValues<IntervalUnit>()
            from interval in Enumerable.Range(1, 30)
            let spec = new ScheduleSpec { Interval = interval, Unit = unit, TimeZone = DateTimeZone.Utc }
            where CompileRules.IsEven(spec) && !IntervalUnits.CountsWholeLargerUnits(spec)
            select spec).ToList();

    /// <param name="spec">The schedule with the uneven interval</param>
    /// <param name="scheduler">The name of the target at the start of a sentence</param>
    public static CompileRefusal Refuse(ScheduleSpec spec, string scheduler)
    {
        var simplest = IntervalUnits.InLargestUnit(spec);

        // 7 days are a week, but that also picks the weekday, so it is only suggested.
        var isWeekly = simplest is { Unit: IntervalUnit.Weeks, Interval: 1 };
        var problem = $"{scheduler} cannot run something {PhraseWriter.Interval(spec)}, because {Reason(isWeekly ? IntervalUnit.Days : simplest.Unit)}.";

        if (isWeekly)
        {
            return new CompileRefusal(problem, Same, [simplest]);
        }

        if (simplest.Unit == IntervalUnit.Weeks)
        {
            return new CompileRefusal(problem, Closest, WeeksAlternative(simplest));
        }

        if (!RunsAboutAsOften(simplest))
        {
            return new CompileRefusal(problem, Closest, ClosestInterval(simplest, EvenIntervals));
        }

        return CollapsesToOneValue(simplest)
            ? new CompileRefusal(problem, Closest, [IntervalUnits.WithInterval(simplest, 1, simplest.Unit + 1)])
            : new CompileRefusal(problem, Restarts, StepAlternative(simplest));
    }

    /// <summary>
    /// For a scheduler that runs the interval, but not together with another part of the phrase
    /// </summary>
    /// <param name="spec">The schedule with the uneven interval</param>
    /// <param name="problem">What the scheduler cannot do, as a full sentence</param>
    public static CompileRefusal RefuseCombination(ScheduleSpec spec, string problem)
    {
        var refusal = Refuse(spec, "");
        return refusal with
        {
            Problem = refusal is { Lead: Restarts, Alternatives.Count: > 0 }
                ? $"{problem} It can do that when {Reason(IntervalUnits.InLargestUnit(spec).Unit)}."
                : problem
        };
    }

    /// <summary>
    /// Why cron cannot run an uneven interval of this unit, to follow "because"
    /// </summary>
    public static string Reason(IntervalUnit unit) => unit switch
    {
        IntervalUnit.Seconds => "it starts counting again each minute",
        IntervalUnit.Minutes => "it starts counting again each hour",
        IntervalUnit.Hours => "it starts counting again each day",
        IntervalUnit.Days => "it starts counting again each month",
        IntervalUnit.Weeks => "it cannot skip weeks",
        IntervalUnit.Months => "it starts counting again each year",
        _ => "it cannot skip years"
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
    /// "every 16 hours at 3pm" has no second run before midnight, so cron's step would be a daily run in
    /// wording that hides it
    /// </summary>
    private static bool CollapsesToOneValue(ScheduleSpec spec) => spec.TimeOfDay is { } time && spec.Unit switch
    {
        IntervalUnit.Minutes => time.Minute % spec.Interval + spec.Interval > 59,
        IntervalUnit.Hours => time.Hour % spec.Interval + spec.Interval > 23,
        _ => false
    };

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
    /// The closest candidate, when it is close enough to be what someone meant
    /// </summary>
    private static IReadOnlyList<ScheduleSpec> ClosestInterval(ScheduleSpec spec, IEnumerable<ScheduleSpec> candidates)
    {
        var closest = FindClosest(Days(spec), candidates);
        var alternative = IntervalUnits.WithInterval(spec, closest.Interval, closest.Unit);

        // "every month between the 1st and 7th" runs every day of the range, not once a month
        var runsOnEachDay = spec.Unit < IntervalUnit.Months && closest.Unit >= IntervalUnit.Months && DayRuleReader.OfMonth(spec).Count > 0;

        return Ratio(Days(spec), Days(closest)) <= LargestIntervalRatio && !HasRoomForOneRun(alternative) && !runsOnEachDay ? [alternative] : [];
    }

    /// <summary>
    /// "every 12 hours between hours 9 and 17" runs once a day, which its wording hides
    /// </summary>
    private static bool HasRoomForOneRun(ScheduleSpec spec) =>
        spec is { HourStep: { } step, HourStart: { } start, HourEnd: { } end } && RangeValues.Expand(start, end, step, 24).Count == 1;

    /// <summary>
    /// The interval with the smallest ratio to a number of days. On a tie the one that runs less often.
    /// </summary>
    public static ScheduleSpec FindClosest(double days, IEnumerable<ScheduleSpec> candidates) =>
        candidates.OrderBy(candidate => Ratio(days, Days(candidate))).ThenByDescending(Days).First();

    /// <summary>
    /// How many times larger the larger of two numbers is
    /// </summary>
    public static double Ratio(double first, double second) => Math.Max(first, second) / Math.Min(first, second);

    /// <summary>
    /// The length of the interval in days
    /// </summary>
    public static double Days(ScheduleSpec spec) => spec.Interval * spec.Unit switch
    {
        IntervalUnit.Seconds => 1 / 86400d,
        IntervalUnit.Minutes => 1 / 1440d,
        IntervalUnit.Hours => 1 / 24d,
        IntervalUnit.Days => 1,
        IntervalUnit.Weeks => 7,
        IntervalUnit.Months => DaysPerYear / 12,
        _ => DaysPerYear
    };
}
