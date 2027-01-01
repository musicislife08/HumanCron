using HumanCron.Cron.Days;
using HumanCron.Models.Internal;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron.Relaxed;

/// <summary>
/// The days of a range that are worth measuring for a phrase. The order only decides between candidates that are equally
/// close.
/// </summary>
/// <param name="range">The range and its weekdays</param>
/// <param name="schedule">The schedule in all of its months</param>
internal sealed class DayRangeCandidates(DayRange range, CronSchedule schedule)
{
    private const int DaysPerWeek = 7;

    private readonly IReadOnlyList<int> _lengths = Lengths(schedule, schedule.Months.Values(1, 12));

    public int LongestMonth => _lengths[^1];

    /// <summary>
    /// The first of the weekdays, in some weeks of the range that are counted from its first day
    /// </summary>
    /// <param name="weeks">1 is the first week</param>
    /// <param name="weekdays">How many of the weekdays</param>
    public DayRule InWeeks(IReadOnlyList<int> weeks, int weekdays) =>
        DayRange.On(DayRange.On(weeks.SelectMany(Week)), range.Weekdays.Take(weekdays));

    /// <summary>
    /// Every so many dates of the range, and only the weekdays among them when the phrase names some
    /// </summary>
    public static DayRule EveryFew(ScheduleSpec spec, int step) =>
        (DayRange.Of(spec) with { Rule = (DaysOfMonth)DayRuleReader.OfMonth(spec with { DayStep = step })[0] }).Allowed;

    /// <summary>
    /// Only for a scheduler that can combine weekdays with dates
    /// </summary>
    public IEnumerable<DayCandidate> OnWeekdays() =>
        range.Weekdays.Count == 0
            ? []
            : Enumerable.Range(1, range.Weekdays.Count).Select(count => InWeeks([1], count))
                .Append(range.Allowed)
                .Select(day => new DayCandidate(day));

    /// <summary>
    /// Dates in every month of the schedule
    /// </summary>
    /// <param name="weeks">The weeks of the range that an interval of weeks runs in, otherwise none</param>
    /// <param name="perMonth">About how many dates a month are asked for</param>
    public IEnumerable<DayCandidate> OnDates(IReadOnlyList<int> weeks, double perMonth)
    {
        // As many days from the start of each week as there are weekdays
        var inWeeks = weeks.SelectMany(week => Week(week).Take(Math.Max(1, range.Weekdays.Count)));

        // A step simply ends with a shorter month, but single dates must be in every month
        IEnumerable<IEnumerable<int>> dates =
        [
            inWeeks, EveryFew(InAnyMonth, perMonth), EveryFew(InEveryMonth, perMonth),
            .. range.Weekdays.Count > 0 || weeks.Count > 0 ? Spread(InEveryMonth, perMonth) : [], // 60 hours stay a step
            .. OfEachWeek(InAnyMonth, perMonth)
        ];

        return dates.Select(chosen => chosen.ToList()).Where(chosen => chosen.Count > 0)
            .Select(chosen => new DayCandidate(Write(chosen))).Distinct();
    }

    /// <summary>
    /// One date in some of the twelve months
    /// </summary>
    public IEnumerable<DayCandidate> InFewerMonths() =>
        from interval in new[] { 2, 3, 4, 6, 12 }
        let months = new Step(1, null, interval).Values(1, 12)
        let shortest = Lengths(schedule, months)[0]
        select new DayCandidate(
            DayRange.On([range.Dates.Where(date => date <= shortest).DefaultIfEmpty(range.Dates[0]).First()]),
            months is [var month] ? new MonthSpecifier.Single(month) : new MonthSpecifier.List(months));

    private IReadOnlyList<int> InEveryMonth => range.Dates.Where(date => date <= _lengths[0]).ToList();

    private IReadOnlyList<int> InAnyMonth => range.Dates.Where(date => date <= LongestMonth).ToList();

    /// <summary>
    /// Seven dates have every weekday once, but only when the shortest month has them too
    /// </summary>
    private IEnumerable<int> Week(int week) =>
        (InEveryMonth is { Count: >= DaysPerWeek } always ? always : InAnyMonth).Skip((week - 1) * DaysPerWeek).Take(DaysPerWeek);

    /// <summary>
    /// Every so many dates, with the step that comes closest to a number of them
    /// </summary>
    private static IEnumerable<int> EveryFew(IReadOnlyList<int> dates, double count)
    {
        var step = IntervalRelaxer.NearestWhole(dates.Count / count);
        return dates.Where((_, index) => index % step == 0);
    }

    /// <summary>
    /// This many dates with about the same distance, when they are at most every second one
    /// </summary>
    private static IEnumerable<IEnumerable<int>> Spread(IReadOnlyList<int> dates, double count)
    {
        var whole = IntervalRelaxer.NearestWhole(count);
        return whole * 2 <= dates.Count ? [Enumerable.Range(0, whole).Select(index => dates[index * dates.Count / whole])] : [];
    }

    /// <summary>
    /// More than every second date: as many days from each 7 days of the range as there are weekdays
    /// </summary>
    private IEnumerable<IEnumerable<int>> OfEachWeek(IReadOnlyList<int> dates, double count)
    {
        var whole = IntervalRelaxer.NearestWhole(count);
        var all = dates.Where((_, index) => index % DaysPerWeek < range.Weekdays.Count);
        return whole * 2 > dates.Count ? [all, all.Take(whole)] : [];
    }

    /// <summary>
    /// Evenly spread dates of the whole month are a step, which reads better: every 4 days
    /// </summary>
    private DaysOfMonth Write(IReadOnlyList<int> dates)
    {
        if (range.Dates is [1, .., 31] && dates is [1, var second, _, ..])
        {
            var step = new Step(1, null, second - 1);
            if (step.Values(1, 31).SequenceEqual(dates))
            {
                return new DaysOfMonth(step);
            }
        }

        return DayRange.On(dates);
    }

    /// <summary>
    /// How long these months are, the shortest first
    /// </summary>
    private static IReadOnlyList<int> Lengths(CronSchedule schedule, IReadOnlyList<int> months) =>
        new[] { schedule.Year ?? 2027, schedule.Year ?? 2028 } // a common year and a leap year
            .SelectMany(year => months.Select(month => DateTime.DaysInMonth(year, month)))
            .Distinct().Order().ToList();
}
