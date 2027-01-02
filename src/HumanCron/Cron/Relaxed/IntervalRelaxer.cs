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

    /// <summary>A step through all days may run this many times as often, otherwise it stops earlier</summary>
    private const double LargestFullStepRatio = 1.2;

    public static readonly ScheduleSpec Monthly = Every(1, IntervalUnit.Months);

    private static readonly IReadOnlyList<ScheduleSpec> MonthsAndYears =
        IntervalAdvice.EvenIntervals.Where(even => even.Unit is IntervalUnit.Months or IntervalUnit.Years).ToList();

    /// <param name="draft">The phrase with the changes so far</param>
    /// <param name="asked">The phrase as it was written, for the message</param>
    /// <param name="dialect">Where it runs</param>
    public static Draft Relax(Draft draft, ScheduleSpec asked, CronDialect dialect)
    {
        var spec = IntervalUnits.Simplify(draft.Spec);
        if (spec is { Unit: IntervalUnit.Seconds, Interval: not 60 } && dialect.Seconds == SecondsField.None)
        {
            return ToMinutes(draft with { Spec = spec }).Because(Refuse(asked, dialect));
        }

        var largest = IntervalUnits.InLargestUnit(draft.Spec);
        if (DayRangeRelaxer.ChangesInterval(spec))
        {
            var inRange = DayRangeRelaxer.Relax(draft with { Spec = largest }, dialect);
            return KeepsIntervalInRange(largest, inRange) ? inRange : inRange.Because(Refuse(asked, dialect));
        }

        if (CompileRules.IsEven(spec) && !SkipsChosenValues(spec))
        {
            return draft with { Spec = spec };
        }

        var relaxed = Relax(draft with { Spec = largest }, dialect);

        // A week is exactly 7 days, but it has to start on some weekday
        if (largest is { Unit: IntervalUnit.Weeks, Interval: 1 } && relaxed.Spec is { Unit: IntervalUnit.Weeks, Interval: 1 })
        {
            return DayRuleReader.OfWeek(draft.Spec).Count > 0
                ? relaxed
                : relaxed.Because($"{dialect.Name} can run {PhraseWriter.Interval(asked)} only on a fixed weekday, and none is named.");
        }

        return relaxed.Because(Refuse(asked, dialect) + DescribeLostWeekday(draft, relaxed, dialect));
    }

    /// <summary>
    /// Why "on monday" became dates, when the interval changed the weekday too. A range of days has its own message.
    /// </summary>
    private static string DescribeLostWeekday(Draft before, Draft after, CronDialect dialect) =>
        before.Spec.DayStart is null && PhraseWriter.Weekdays(before.Spec) is { } weekdays &&
        PhraseWriter.Weekdays(after.Spec) is null && after.Day is null or DaysOfMonth
            ? dialect.BothDayFieldsMatch
                ? $" It also cannot pick the first day of \"on {weekdays}\", so it uses the date."
                : $" It also cannot combine \"on {weekdays}\" with dates, so it uses dates only."
            : "";

    /// <summary>
    /// The first weekday as the phrase lists them, or Monday to Friday as one rule
    /// </summary>
    public static DayRule FirstOf(ScheduleSpec spec) => DayRuleReader.OfWeek(spec)[0].Days switch
    {
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday] => new NearestWeekday(1),
        _ => new NthWeekday(FirstWeekday(spec), 1)
    };

    public static DayOfWeek FirstWeekday(ScheduleSpec spec) => spec.DayPattern switch
    {
        DayPattern.Weekdays => DayOfWeek.Monday,
        DayPattern.Weekends => DayOfWeek.Saturday,
        _ => spec.DayOfWeek ?? spec.DayOfWeekStart ?? spec.DayOfWeekList![0]
    };

    public static DayOfWeek LastWeekday(ScheduleSpec spec) => spec.DayPattern switch
    {
        DayPattern.Weekdays => DayOfWeek.Friday,
        DayPattern.Weekends => DayOfWeek.Sunday,
        _ => spec.DayOfWeek ?? spec.DayOfWeekEnd ?? spec.DayOfWeekList![^1]
    };

    /// <summary>
    /// The number of days whose step through the month runs about as often, or null when only months do
    /// </summary>
    public static int? DayStep(double days)
    {
        var whole = NearestWhole(days);
        return whole >= LongestMonth || Math.Ceiling((double)LongestMonth / whole) * days / LongestMonth > IntervalAdvice.LargestStepRatio
            ? null
            : whole;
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
        var daily = draft.Spec with { Interval = 1, Unit = IntervalUnit.Days };
        return DayStep(days) switch
        {
            null => draft with { Spec = InMonths(draft.Spec, days) },
            1 => draft with { Spec = daily },
            7 or 14 or 21 => InWeeks(draft, NearestWhole(days) / 7),
            { } step => draft with { Spec = daily, Day = new DaysOfMonth(new Step(1, null, step)) }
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
    /// The interval is relaxed first, and the weekdays stay where the scheduler can combine them with dates
    /// </summary>
    private static Draft OnWeekdays(Draft draft, IReadOnlyList<DayOfWeek> weekdays, CronDialect dialect)
    {
        var spec = draft.Spec;
        if (spec.Unit == IntervalUnit.Weeks)
        {
            return InWeeksOnWeekdays(draft, spec.Interval, weekdays, dialect);
        }

        var days = IntervalAdvice.Days(spec);
        var daily = CompileRules.WithoutWeekdays(spec) with { Interval = 1, Unit = IntervalUnit.Days };
        switch (DayStep(days))
        {
            case null:
                var monthly = InMonths(CompileRules.WithoutWeekdays(spec), days);
                return new Draft(monthly, DayRelaxer.Fit(FirstOf(spec), draft.Build(), dialect), draft.Problems);
            case 1:
                return draft with { Spec = spec with { Interval = 1, Unit = IntervalUnit.Days } };
            case 7 or 14 or 21:
                return InWeeksOnWeekdays(draft, NearestWhole(days) / 7, weekdays, dialect);
            case { } step when dialect.BothDayFieldsMatch:
                var both = new WeekdaysOnDates(new DaysOfMonth(new Step(1, null, step)), weekdays);

                // Every 10 days in January can miss Monday for a whole year
                return draft with
                {
                    Spec = daily,
                    Day = DayRelaxer.MissesAYear(draft.Build() with { Day = both }) ? FirstOf(spec) : both
                };
            default:
                // Only some of the counted days are one of the weekdays
                var distance = days * 7 / weekdays.Count;
                return DayStep(distance) is null
                    ? draft with { Spec = InMonths(daily, distance) }
                    : draft with { Spec = daily, Day = Spread(distance) };
        }
    }

    /// <summary>
    /// Evenly spaced dates of the whole month, at least one
    /// </summary>
    /// <param name="distance">The days between two runs, which need not be whole</param>
    private static DaysOfMonth Spread(double distance)
    {
        var step = new Step(1, null, NearestWhole(distance));
        var all = step.Values(1, LongestMonth);
        var asked = Math.Max(1, LongestMonth / distance);
        return IntervalAdvice.Ratio(all.Count, asked) > LargestFullStepRatio
            ? new DaysOfMonth(new ValueList(all.Take(NearestWhole(asked)).ToList()))
            : new DaysOfMonth(step);
    }

    private static Draft InWeeksOnWeekdays(Draft draft, int interval, IReadOnlyList<DayOfWeek> weekdays, CronDialect dialect)
    {
        var spec = draft.Spec;
        if (interval == 1)
        {
            return draft with { Spec = spec with { Interval = 1, Unit = IntervalUnit.Weeks } };
        }

        IReadOnlyList<int> weeks = interval < 4 ? [1, 1 + interval] : [1];
        DayRule day = (weeks, weekdays) switch
        {
            // Where a date and a weekday cannot both match, as many days from the start of each week
            _ when !dialect.BothDayFieldsMatch => new DaysOfMonth(new ValueList(
                weeks.SelectMany(week => Enumerable.Range(week * 7 - 6, weekdays.Count)).ToList())),
            ([1], [var weekday]) => new NthWeekday(weekday, 1),
            _ => new WeekdaysInWeeks(weeks, weekdays)
        };
        var rest = CompileRules.WithoutWeekdays(spec);

        return draft with { Day = day, Spec = interval < 4 ? rest with { Interval = 1, Unit = IntervalUnit.Months } : InMonths(rest, interval * 7) };
    }

    /// <summary>
    /// Whether days in a range are exactly those of the interval: every Monday of the range, or every 2 days from its first
    /// day on when they are a Monday. A week has to start on a weekday, which a range alone does not name.
    /// </summary>
    private static bool KeepsIntervalInRange(ScheduleSpec spec, Draft relaxed)
    {
        if (DayRuleReader.OfWeek(spec).Count == 0 || spec.Unit is not (IntervalUnit.Days or IntervalUnit.Weeks))
        {
            return false;
        }

        // Another day instead of Monday has its own message
        if (spec.Unit == IntervalUnit.Weeks)
        {
            return spec.Interval == 1;
        }

        var exact = CronScheduleBuilder.Build(spec) with { Day = DayRangeCandidates.EveryFew(spec, spec.Interval) };
        return !DayRelaxer.MissesAYear(exact) && exact.HasSameFireTimes(relaxed.Build());
    }

    /// <summary>
    /// "Unix cron cannot run every 2 years." Shorter intervals depend on the rest of the phrase, so that is named too. Without
    /// quotes, because it can use other words than the phrase did.
    /// </summary>
    private static string Refuse(ScheduleSpec asked, CronDialect dialect)
    {
        var limits = asked.Unit <= IntervalUnit.Weeks ? PhraseWriter.Limits(asked with { Year = null }) : null;
        var what = limits is null ? PhraseWriter.Interval(asked) : $"{PhraseWriter.Interval(asked)} {NameTimes(asked, limits)}";

        return $"{dialect.Name} cannot run {PhraseText.Capitalize(WithoutEachMonth(what))}{Reason(asked, limits is not null, dialect)}.";
    }

    /// <summary>
    /// "between 9am and 5pm" instead of "between hours 9 and 17", unless it also runs later in the last hour
    /// </summary>
    private static string NameTimes(ScheduleSpec asked, string limits) =>
        asked is { HourStart: { } start, HourEnd: { } end } && (asked.EndsOnTheHour || !RunsInsideTheHour(asked))
            ? limits.Replace($"between hours {start} and {end}", $"between {PhraseText.Hour(start)} and {PhraseText.Hour(end)}", StringComparison.Ordinal)
            : limits;

    private static bool RunsInsideTheHour(ScheduleSpec spec) =>
        spec.MinuteList is { Count: > 0 } || spec.MinuteStart.HasValue || (spec.Unit < IntervalUnit.Hours && IntervalAdvice.Days(spec) * 24 % 1 != 0);

    /// <summary>
    /// <see cref="PhraseWriter"/> ends a range of days with "of each month", which the phrase may not say
    /// </summary>
    public static string WithoutEachMonth(string text) => text.Replace(" of each month", "", StringComparison.Ordinal);

    private static string Reason(ScheduleSpec asked, bool hasLimits, CronDialect dialect)
    {
        var simplest = IntervalUnits.InLargestUnit(asked);
        return simplest switch
        {
            { Unit: IntervalUnit.Seconds } when dialect.Seconds == SecondsField.None => ", because it can only start a job on the full minute",
            { Unit: IntervalUnit.Years } => "", // the sentence says it all
            { Unit: IntervalUnit.Weeks, Interval: 1 } => ", because it counts weeks by their weekday and none is named",
            _ when SkipsChosenValues(simplest) && CompileRules.IsEven(simplest) =>
                $", because it cannot leave out a named {(simplest.Unit == IntervalUnit.Hours ? "hour" : "minute")}",
            _ when dialect.RunsUnevenIntervals && !CompileRules.IsEven(simplest) =>
                hasLimits ? ", because it can run this interval only without such limits" : "",
            _ when simplest.Unit == IntervalUnit.Days || !CompileRules.IsEven(simplest) => $", because {IntervalAdvice.Reason(simplest.Unit)}",
            _ => ""
        };
    }

    private static ScheduleSpec Every(int interval, IntervalUnit unit) => new() { Interval = interval, Unit = unit, TimeZone = DateTimeZone.Utc };
}
