using HumanCron.Cron.Days;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron.Relaxed;

/// <summary>
/// Compares days with a range on real dates, in every month of the sampled years
/// </summary>
internal sealed class DayRangeMeasure
{
    private readonly DayRange _range;
    private readonly CronSchedule _schedule;
    private readonly IReadOnlyList<DateOnly> _monthsInRange;
    private readonly IReadOnlyList<int> _monthsWithDay;

    /// <param name="range">What the phrase allows</param>
    /// <param name="schedule">The schedule in all of its months</param>
    public DayRangeMeasure(DayRange range, CronSchedule schedule)
    {
        _range = range;
        _schedule = schedule;
        _monthsInRange = FirstOfEachMonth(Dates(range.Rule));

        var allowed = Dates(range.Allowed);
        AllowedDays = allowed.Count;
        var months = FirstOfEachMonth(allowed);
        MonthsWithDay = months.Count;
        _monthsWithDay = months.Select(date => date.Month).Distinct().ToList();
    }

    /// <summary>
    /// How many days of all sampled years the phrase allows
    /// </summary>
    public int AllowedDays { get; }

    /// <summary>
    /// In how many months of all sampled years the phrase allows a day
    /// </summary>
    public int MonthsWithDay { get; }

    /// <summary>
    /// The months of all sampled years
    /// </summary>
    public int Months => _schedule.Months.Values(1, 12).Count * Years;

    private int Years => _schedule.Year is null ? CronSchedule.SampleYears : 1;

    /// <summary>
    /// How often these days occur in all sampled years
    /// </summary>
    public int Count(DayRule day) => Dates(day).Count;

    /// <summary>
    /// The dates of a candidate, or null when it does not run in a year, or in a month that the phrase reaches
    /// </summary>
    /// <param name="day">The days</param>
    /// <param name="months">Its months, which can be fewer than those of the schedule</param>
    public IReadOnlyList<DateOnly>? Run(DayRule day, CronField months)
    {
        var chosen = months.Values(1, 12);
        var runs = (_schedule with { Day = day, Months = months }).SampleDates().ToList();
        var reached = FirstOfEachMonth(runs);
        if (reached.Select(date => date.Year).Distinct().Count() < Years)
        {
            return null;
        }

        // A weekday is not in every month of most ranges, so there a month counts when it has a run in some year
        var reachesAll = day is WeekdaysOnDates
            ? _monthsWithDay.Count(chosen.Contains) == reached.Select(date => date.Month).Distinct().Count()
            : _monthsInRange.Count(date => chosen.Contains(date.Month)) == reached.Count;
        return reachesAll ? runs : null;
    }

    /// <summary>
    /// Which part of the runs is on one of the weekdays
    /// </summary>
    public double ShareOnWeekdays(IReadOnlyList<DateOnly> runs) =>
        _range.Weekdays.Count == 0 ? 1 : (double)runs.Count(date => _range.Weekdays.Contains(date.DayOfWeek)) / runs.Count;

    private List<DateOnly> Dates(DayRule day) => (_schedule with { Day = day }).SampleDates().ToList();

    /// <param name="dates">In order</param>
    private static List<DateOnly> FirstOfEachMonth(IReadOnlyList<DateOnly> dates) =>
        dates.Where((date, index) => index == 0 || dates[index - 1].Month != date.Month || dates[index - 1].Year != date.Year).ToList();
}
