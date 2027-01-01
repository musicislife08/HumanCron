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

        // Every 3 months or every year already say which months
        var onDates = draft with { Day = InsteadOfWeekdays(Dates(spec), weekdays.Count) };
        return spec is { Unit: IntervalUnit.Months, Interval: > 1 } or { Unit: IntervalUnit.Years }
            ? onDates
            : WithWeekdayRate(onDates, weekdays.Count);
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

        // Weeks run on all of their weekdays, days on one
        var kept = spec.Unit == IntervalUnit.Weeks ? weekdays : First(spec);
        if (IntervalRelaxer.DayStep(days) is not { } step || (spec.Unit == IntervalUnit.Weeks && spec.Interval > 3))
        {
            return Once(draft with { Spec = IntervalRelaxer.InMonths(spec, days) }, days, [1], kept, dialect);
        }

        if (weekdays is null)
        {
            return draft with { Spec = daily, Day = Spread(dates, days) };
        }

        if (spec.Unit == IntervalUnit.Weeks)
        {
            return Once(draft with { Spec = daily }, days, [1, 1 + spec.Interval], kept, dialect);
        }

        if (dialect.BothDayFieldsMatch)
        {
            return step >= dates.Count
                ? Once(draft with { Spec = daily }, days, [1], kept, dialect)
                : KeepWeekday(draft with
                {
                    Spec = daily, Day = new WeekdaysOnDates(OnDates(dates.Where((_, index) => index % step == 0)), weekdays)
                }, days, dialect);
        }

        // Only some of the counted days are one of the weekdays. Less than a week alone would run in every month, so there all
        // of the weekdays decide how often.
        // Counting starts again with the range, so 3 days from the 1st to the 7th are 3 days of 7.
        var counted = spec.Unit == IntervalUnit.Days ? dates.Count / Math.Ceiling((double)dates.Count / spec.Interval) : days;
        var distance = counted * 7 / weekdays.Count;
        var spread = draft with { Spec = daily, Day = Spread(dates, distance) };
        return step >= dates.Count ? WithWeekdayRate(spread, days < 7 ? weekdays.Count : 1)
            : distance > dates.Count ? InFewerMonths(spread, distance / dates.Count)
            : spread;
    }

    /// <summary>
    /// Whether the range has one of the weekdays in every year, in the months of a schedule
    /// </summary>
    public static bool HasWeekdayEveryYear(ScheduleSpec spec, CronSchedule schedule) =>
        !DayRelaxer.MissesAYear(schedule with { Day = WeekdaysInRange(spec) });

    /// <summary>
    /// Once in each month, or in each of the given weeks of the range, on the weekday where the scheduler can combine it
    /// with dates
    /// </summary>
    private static Draft Once(
        Draft draft, double days, IReadOnlyList<int> weeks, IReadOnlyList<DayOfWeek>? weekdays, CronDialect dialect)
    {
        var dates = Dates(draft.Spec);
        var once = draft with { Day = InWeek(dates, weeks, weekdays, dialect) };
        return weekdays is null ? once
            : dialect.BothDayFieldsMatch ? KeepWeekday(once, days, dialect)
            : dates.Count < 7 ? WithWeekdayRate(draft with { Day = InsteadOfWeekdays(dates, weekdays.Count) }, weekdays.Count)
            : once;
    }

    /// <summary>
    /// Skipping days of the range must not lose a weekday that the range itself has in every year. Then the weekday runs without
    /// the skipping, unless a date comes closer to how often the phrase asks.
    /// </summary>
    private static Draft KeepWeekday(Draft draft, double days, CronDialect dialect)
    {
        var schedule = draft.Build();
        if (!DayRelaxer.MissesAYear(schedule) || !HasWeekdayEveryYear(draft.Spec, schedule))
        {
            return draft;
        }

        var dates = Dates(draft.Spec);
        var all = WeekdaysInRange(draft.Spec);
        var asked = Count(all) / days;
        DayRule date = OnDates([dates[0]]);
        DayRule[] candidates = [InWeek(dates, [1], First(draft.Spec), dialect), all];
        var closest = candidates.Where(day => !DayRelaxer.MissesAYear(schedule with { Day = day })).MinBy(Distance)!;

        return draft with { Day = Distance(closest) <= Distance(date) ? closest : date };

        double Count(DayRule day) => (schedule with { Day = day }).SampleDates().Count();
        double Distance(DayRule day) => IntervalAdvice.Ratio(Count(day), asked);
    }

    private static WeekdaysOnDates WeekdaysInRange(ScheduleSpec spec) => new(
        (DaysOfMonth)DayRuleReader.OfMonth(spec with { DayStep = null })[0], DayRuleReader.OfWeek(spec)[0].Days);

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
    /// About as many dates of the range as it has of the weekdays
    /// </summary>
    private static DaysOfMonth InsteadOfWeekdays(IReadOnlyList<int> dates, int weekdays) =>
        // Most of the week: the same number of dates from each 7 days of the range
        weekdays >= 5 ? OnDates(dates.Where((_, index) => index % 7 < weekdays)) : Spread(dates, 7d / weekdays);

    /// <summary>
    /// A range shorter than a week does not have the weekday in every month, so dates in its place run in fewer months
    /// </summary>
    private static Draft WithWeekdayRate(Draft draft, int weekdays)
    {
        var weekdaysInRange = Dates(draft.Spec).Count * weekdays / 7d;
        var months = draft.Spec.Unit == IntervalUnit.Months ? draft.Spec.Interval : 1;
        return weekdaysInRange >= 1 || draft.Spec.Unit == IntervalUnit.Years ? draft : InFewerMonths(draft, months / weekdaysInRange);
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
