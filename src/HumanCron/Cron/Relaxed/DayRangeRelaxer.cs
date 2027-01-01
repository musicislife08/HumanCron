using HumanCron.Cron.Days;
using HumanCron.Models.Internal;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron.Relaxed;

/// <summary>
/// Runs something inside a range of days, such as the 1st to the 15th. The interval is relaxed first, and then runs at
/// least once in the range in each of its months. A weekday stays where the scheduler can combine it with dates.
/// </summary>
internal static class DayRangeRelaxer
{
    private const int LongestMonth = 31;
    private const int ShortestMonth = 28;

    /// <summary>A step through all days may run this many times as often, otherwise it stops earlier</summary>
    private const double LargestFullStepRatio = 1.2;

    /// <summary>
    /// A weekday in a range of days, when the interval needs no change
    /// </summary>
    public static Draft Combine(Draft draft, CronDialect dialect)
    {
        var spec = draft.Spec;
        if (draft.Day is not null || spec.DayStart is null || DayRuleReader.OfWeek(spec) is not [{ Days: var weekdays }])
        {
            return draft;
        }

        if (dialect.BothDayFieldsMatch)
        {
            return draft with { Day = new WeekdaysOnDates((DaysOfMonth)DayRuleReader.OfMonth(spec)[0], weekdays) };
        }

        var dates = Dates(spec);

        // Most of the week: the same number of dates from each 7 days of the range
        var day = weekdays.Count >= 5
            ? OnDates(dates.Where((_, index) => index % 7 < weekdays.Count))
            : Spread(dates, 7d / weekdays.Count);

        // Every 3 months or every year already say which months
        var choosesMonths = spec is { Unit: IntervalUnit.Months, Interval: > 1 } or { Unit: IntervalUnit.Years };
        return choosesMonths ? draft with { Day = day } : WithWeekdayRate(draft with { Day = day }, dates, weekdays);
    }

    /// <summary>
    /// An interval of a day or more that cron cannot run as it is
    /// </summary>
    public static Draft Relax(Draft draft, CronDialect dialect)
    {
        var spec = draft.Spec;
        var dates = Dates(spec);
        var weekdays = DayRuleReader.OfWeek(spec).FirstOrDefault()?.Days;
        var days = IntervalAdvice.Days(spec);
        var daily = spec with { Interval = 1, Unit = IntervalUnit.Days };

        if (IntervalRelaxer.DayStep(days) is not { } step || (spec.Unit == IntervalUnit.Weeks && spec.Interval > 3))
        {
            // Once in the range. Weeks run on all of their weekdays, days on one.
            return draft with
            {
                Spec = IntervalRelaxer.InMonths(spec, days),
                Day = InWeek(dates, [1], spec.Unit == IntervalUnit.Weeks ? weekdays : First(spec), dialect)
            };
        }

        if (weekdays is null)
        {
            return draft with { Spec = daily, Day = Spread(dates, days) };
        }

        if (spec.Unit == IntervalUnit.Weeks)
        {
            return draft with { Spec = daily, Day = InWeek(dates, [1, 1 + spec.Interval], weekdays, dialect) };
        }

        if (step >= dates.Count)
        {
            // Less than a week alone would run in every month, so there the weekday decides how often
            var once = draft with { Spec = daily, Day = InWeek(dates, [1], First(spec), dialect) };
            return days < 7 && !dialect.BothDayFieldsMatch ? WithWeekdayRate(once, dates, weekdays) : once;
        }

        if (dialect.BothDayFieldsMatch)
        {
            return draft with { Spec = daily, Day = new WeekdaysOnDates(OnDates(dates.Where((_, index) => index % step == 0)), weekdays) };
        }

        // Only some of the counted days are one of the weekdays, so that not every month has to have one
        var distance = days * 7 / weekdays.Count;
        var spread = draft with { Spec = daily, Day = Spread(dates, distance) };
        return distance > dates.Count ? InFewerMonths(spread, distance / dates.Count) : spread;
    }

    /// <summary>
    /// Evenly spaced dates, at least one
    /// </summary>
    /// <param name="dates">The dates to choose from, in the order of the range</param>
    /// <param name="distance">The days between two runs, which need not be whole</param>
    public static DaysOfMonth Spread(IReadOnlyList<int> dates, double distance)
    {
        var step = IntervalRelaxer.NearestWhole(distance);
        var all = dates.Where((_, index) => index % step == 0).ToList();
        var asked = Math.Max(1, dates.Count / distance);
        if (IntervalAdvice.Ratio(all.Count, asked) > LargestFullStepRatio)
        {
            return OnDates(all.Take(IntervalRelaxer.NearestWhole(asked)));
        }

        return dates.Count == LongestMonth && dates[0] == 1 && step > 1 ? new DaysOfMonth(new Step(1, null, step)) : OnDates(all);
    }

    /// <summary>
    /// The 1st to the 31st
    /// </summary>
    public static IReadOnlyList<int> WholeMonth => Enumerable.Range(1, LongestMonth).ToList();

    /// <summary>
    /// The weekdays in some weeks of the range, counted from its first day. Without weekdays, the first day of each week.
    /// Where a date and a weekday cannot both match, as many dates as there are weekdays.
    /// </summary>
    private static DayRule InWeek(IReadOnlyList<int> dates, IReadOnlyList<int> weeks, IReadOnlyList<DayOfWeek>? weekdays, CronDialect dialect)
    {
        // Seven dates have every weekday once, but only when February has them too
        if (dates.Where(date => date <= ShortestMonth).ToList() is { Count: >= 7 } always)
        {
            dates = always;
        }

        var length = weekdays is not null && dialect.BothDayFieldsMatch ? 7 : weekdays?.Count ?? 1;
        var chosen = OnDates(weeks.SelectMany(week => dates.Skip(week * 7 - 7).Take(length)));
        return weekdays is not null && dialect.BothDayFieldsMatch ? new WeekdaysOnDates(chosen, weekdays) : chosen;
    }

    private static IReadOnlyList<DayOfWeek>? First(ScheduleSpec spec) =>
        DayRuleReader.OfWeek(spec).Count == 0 ? null : [IntervalRelaxer.FirstWeekday(spec)];

    /// <summary>
    /// A range shorter than a week does not have the weekday in every month, so dates in its place run in fewer months
    /// </summary>
    private static Draft WithWeekdayRate(Draft draft, IReadOnlyList<int> dates, IReadOnlyList<DayOfWeek> weekdays)
    {
        var weekdaysInRange = dates.Count * weekdays.Count / 7d;
        return weekdaysInRange >= 1 ? draft : InFewerMonths(draft, 1 / weekdaysInRange);
    }

    private static Draft InFewerMonths(Draft draft, double months)
    {
        var spec = draft.Spec;
        if (spec.Month is not MonthSpecifier.None)
        {
            return draft;
        }

        var spread = IntervalRelaxer.InMonths(spec, months * IntervalAdvice.Days(IntervalRelaxer.Monthly));
        var interval = spread.Unit == IntervalUnit.Years ? 12 : spread.Interval;
        return interval switch
        {
            1 => draft,
            12 => draft with { Spec = spec with { Month = new MonthSpecifier.Single(1) } },
            _ => draft with { Spec = spec with { Month = new MonthSpecifier.List(new Step(1, null, interval).Values(1, 12)) } }
        };
    }

    /// <summary>
    /// The dates of the range in its own order: the 25th to the 5th starts with the 25th
    /// </summary>
    private static IReadOnlyList<int> Dates(ScheduleSpec spec)
    {
        var start = spec.DayStart!.Value;
        var length = (spec.DayEnd!.Value - start + LongestMonth) % LongestMonth + 1;
        return Enumerable.Range(start - 1, length).Select(day => day % LongestMonth + 1).ToList();
    }

    /// <summary>
    /// Dates from a range, so that a missing 31st simply ends the month
    /// </summary>
    private static DaysOfMonth OnDates(IEnumerable<int> dates) =>
        new(new ValueList(dates.Distinct().Order().ToList()), IsWrappedRange: true);
}
