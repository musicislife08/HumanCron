using HumanCron.Cron.Days;
using HumanCron.Models.Internal;
using HumanCron.Utilities;
using NodaTime;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron.Relaxed;

/// <summary>
/// Replaces an interval that does not fit cron with the closest one that does, and keeps the other parts of the phrase
/// </summary>
internal static class IntervalRelaxer
{
    private const int LongestMonth = 31;

    public static readonly ScheduleSpec Monthly = Every(1, IntervalUnit.Months);

    private static readonly IReadOnlyList<ScheduleSpec> MonthsAndYears =
        IntervalAdvice.EvenIntervals.Where(even => even.Unit is IntervalUnit.Months or IntervalUnit.Years).ToList();

    /// <summary>Two and three weeks run on two days of the month, so they work too</summary>
    private static readonly IReadOnlyList<ScheduleSpec> WeeksAndLonger =
        [Every(1, IntervalUnit.Weeks), Every(2, IntervalUnit.Weeks), Every(3, IntervalUnit.Weeks), .. MonthsAndYears];

    /// <param name="draft">The phrase with the changes so far</param>
    /// <param name="asked">The phrase as it was written, for the message</param>
    /// <param name="dialect">Where it runs</param>
    public static Draft Relax(Draft draft, ScheduleSpec asked, CronDialect dialect)
    {
        var spec = IntervalUnits.Simplify(draft.Spec);
        if (spec.Unit == IntervalUnit.Seconds && dialect.Seconds == SecondsField.None)
        {
            return ToMinutes(draft with { Spec = spec }).Because(Refuse(asked, dialect));
        }

        if (CompileRules.IsEven(spec) && !SkipsChosenValues(spec) && !IsWeekInDayRange(spec))
        {
            return draft with { Spec = spec };
        }

        var relaxed = Relax(draft with { Spec = IntervalUnits.InLargestUnit(draft.Spec) }, dialect);

        // A week is exactly 7 days, but it has to start on some weekday
        if (IsAWeek(draft.Spec) && relaxed.Spec is { Unit: IntervalUnit.Weeks, Interval: 1 })
        {
            return DayRuleReader.OfWeek(draft.Spec).Count > 0
                ? relaxed
                : relaxed.Because($"{dialect.Name} can run {PhraseWriter.Interval(asked)} only on a fixed weekday, and none is named.");
        }

        return relaxed.Because(Refuse(asked, dialect));
    }

    /// <summary>
    /// The whole number with the smallest ratio to another number, at least 1. On a tie the larger one.
    /// </summary>
    public static int NearestWhole(double number)
    {
        var below = Math.Max(1, (int)Math.Floor(number));
        return number / below < (below + 1) / number ? below : below + 1;
    }

    /// <summary>
    /// The same schedule every so many months, or every year. Months that the phrase names stay as they are.
    /// </summary>
    public static ScheduleSpec InMonths(ScheduleSpec spec, double days)
    {
        var closest = IntervalAdvice.FindClosest(days, MonthsAndYears);
        return spec with { Interval = closest.Interval, Unit = closest.Unit };
    }

    private static Draft Relax(Draft draft, CronDialect dialect)
    {
        var spec = draft.Spec;
        return spec.Unit switch
        {
            IntervalUnit.Seconds or IntervalUnit.Minutes or IntervalUnit.Hours when IntervalAdvice.Days(spec) < 1 =>
                draft with { Spec = WithinTheDay(spec) },
            IntervalUnit.Months => draft with { Spec = FitsAsStep(spec, 12, 0) ? spec : spec with { Interval = 1, Unit = IntervalUnit.Years } },
            IntervalUnit.Years => draft with { Spec = spec with { Interval = 1 } },
            _ when spec.DayStart.HasValue => draft with { Spec = DayRangeRelaxer.Spread(spec) },
            _ when DayRuleReader.OfMonth(spec).Count > 0 => draft with { Spec = spec with { Interval = 1, Unit = IntervalUnit.Days } },
            _ when DayRuleReader.OfWeek(spec) is [var weekdays] => OnWeekdays(draft, weekdays.Days, dialect),
            IntervalUnit.Weeks => InWeeks(draft, spec.Interval),
            _ => InDays(draft, IntervalAdvice.Days(spec))
        };
    }

    /// <summary>
    /// Every minute, or the nearest number of minutes
    /// </summary>
    private static Draft ToMinutes(Draft draft)
    {
        var minutes = IntervalUnits.WithInterval(draft.Spec, NearestWhole(draft.Spec.Interval / 60d), IntervalUnit.Minutes);
        return draft with { Spec = CompileRules.IsEven(minutes) ? RunOnceInChosenValues(minutes) : WithinTheDay(minutes) };
    }

    /// <summary>
    /// Cron's own step when it runs about as often, otherwise the closest interval that divides the minute, hour or day
    /// </summary>
    private static ScheduleSpec WithinTheDay(ScheduleSpec spec)
    {
        var fits = spec.Unit switch
        {
            IntervalUnit.Seconds => FitsAsStep(spec, 60, 0),
            IntervalUnit.Minutes => FitsAsStep(spec, 60, spec.TimeOfDay?.Minute ?? 0),
            _ => FitsAsStep(spec, 24, spec.TimeOfDay?.Hour ?? 0)
        };
        if (fits)
        {
            return RunOnceInChosenValues(spec);
        }

        var closest = IntervalAdvice.FindClosest(IntervalAdvice.Days(spec), IntervalAdvice.EvenIntervals);
        return RunOnceInChosenValues(IntervalUnits.WithInterval(spec, closest.Interval, closest.Unit));
    }

    /// <summary>
    /// Whether cron's own step, which starts again in every minute, hour, day or year, runs about as often as the interval
    /// </summary>
    /// <param name="spec">The interval</param>
    /// <param name="size">The number of values in the field</param>
    /// <param name="included">A value it must run at: every 45 minutes at 9:10 is at minutes 10 and 55</param>
    private static bool FitsAsStep(ScheduleSpec spec, int size, int included) =>
        spec.Interval < size &&
        IntervalAdvice.Ratio(
            (double)size / RangeValues.Expand(included % spec.Interval, size - 1, spec.Interval, size).Count,
            spec.Interval) <= IntervalAdvice.LargestStepRatio;

    /// <summary>
    /// "every 90 minutes at hours 9,17" runs once in each of those hours
    /// </summary>
    private static ScheduleSpec RunOnceInChosenValues(ScheduleSpec spec) => SkipsChosenValues(spec) ? spec with { Interval = 1 } : spec;

    private static bool SkipsChosenValues(ScheduleSpec spec) => spec is
        { Unit: IntervalUnit.Minutes, Interval: > 1, MinuteList.Count: > 0 } or
        { Unit: IntervalUnit.Hours, Interval: > 1, HourList.Count: > 0 };

    /// <summary>
    /// A number of days that need not be whole: 36 hours is 1.5
    /// </summary>
    private static Draft InDays(Draft draft, double days)
    {
        var whole = NearestWhole(days);
        var runsPerMonth = Math.Ceiling((double)LongestMonth / whole);
        return whole switch
        {
            _ when whole >= LongestMonth || runsPerMonth * days / LongestMonth > IntervalAdvice.LargestStepRatio => draft with { Spec = InMonths(draft.Spec, days) },
            7 or 14 or 21 => InWeeks(draft, whole / 7),
            1 => draft with { Spec = draft.Spec with { Interval = 1, Unit = IntervalUnit.Days } },
            _ => draft with
            {
                Spec = draft.Spec with { Interval = 1, Unit = IntervalUnit.Days }, Day = new DaysOfMonth(new Step(1, null, whole))
            }
        };
    }

    private static Draft InWeeks(Draft draft, int weeks)
    {
        var spec = draft.Spec;
        return weeks switch
        {
            1 => draft with { Spec = spec with { Interval = 1, Unit = IntervalUnit.Weeks } },
            2 or 3 => draft with { Spec = spec with { Interval = 1, Unit = IntervalUnit.Months, DayList = [1, 1 + weeks * 7] } },
            _ => draft with { Spec = InMonths(spec, weeks * 7) }
        };
    }

    /// <summary>
    /// A day counts only when it is one of the weekdays, so every 2 days on Monday is every second Monday
    /// </summary>
    private static Draft OnWeekdays(Draft draft, IReadOnlyList<DayOfWeek> weekdays, CronDialect dialect)
    {
        var spec = draft.Spec;
        var closest = IntervalAdvice.FindClosest(IntervalAdvice.Days(spec) * (spec.Unit == IntervalUnit.Weeks ? 1 : 7), WeeksAndLonger);
        if (closest is { Unit: IntervalUnit.Weeks, Interval: 1 })
        {
            return draft with { Spec = spec with { Interval = 1, Unit = IntervalUnit.Weeks } };
        }

        IReadOnlyList<int> weeks = closest.Unit == IntervalUnit.Weeks ? [1, 1 + closest.Interval] : [1];
        DayRule day = (weeks, weekdays) switch
        {
            // Where a date and a weekday cannot both match, as many days from the start of each week
            _ when !dialect.BothDayFieldsMatch => new DaysOfMonth(new ValueList(
                weeks.SelectMany(week => Enumerable.Range(week * 7 - 6, weekdays.Count)).ToList())),
            ([1], [var weekday]) => new NthWeekday(weekday, 1),
            _ => new WeekdaysInWeeks(weeks, weekdays)
        };

        return draft with
        {
            Day = day,
            Spec = CompileRules.WithoutWeekdays(spec) with
            {
                Interval = closest.Unit == IntervalUnit.Weeks ? 1 : closest.Interval,
                Unit = closest.Unit == IntervalUnit.Weeks ? IntervalUnit.Months : closest.Unit
            }
        };
    }

    private static bool IsAWeek(ScheduleSpec spec) =>
        IntervalUnits.InLargestUnit(spec) is { Unit: IntervalUnit.Weeks, Interval: 1 };

    private static bool IsWeekInDayRange(ScheduleSpec spec) => spec is { Unit: IntervalUnit.Weeks, DayStart: not null };

    /// <summary>
    /// "Unix cron cannot run every 2 years." Shorter intervals depend on the rest of the phrase, so it is quoted with them.
    /// </summary>
    private static string Refuse(ScheduleSpec asked, CronDialect dialect)
    {
        var interval = PhraseWriter.Interval(asked);
        var limits = asked.Unit <= IntervalUnit.Weeks ? PhraseWriter.Limits(asked with { Year = null }) : null;
        var what = limits is null ? interval : $"\"{interval} {limits}\"";

        return $"{dialect.Name} cannot run {what}{Reason(asked, dialect)}.";
    }

    private static string Reason(ScheduleSpec asked, CronDialect dialect)
    {
        var simplest = IntervalUnits.InLargestUnit(asked);
        return simplest switch
        {
            { Unit: IntervalUnit.Seconds } when dialect.Seconds == SecondsField.None => ", because it can only start a job on the full minute",
            { Unit: IntervalUnit.Years } => "", // the sentence says it all
            _ when CompileRules.IsEven(simplest) => "", // the rest of the phrase is the problem
            _ => $", because {IntervalAdvice.Reason(simplest.Unit)}"
        };
    }

    private static ScheduleSpec Every(int interval, IntervalUnit unit) => new() { Interval = interval, Unit = unit, TimeZone = DateTimeZone.Utc };
}
