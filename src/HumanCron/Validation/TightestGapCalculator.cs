using System;
using System.Collections.Generic;
using System.Linq;
using HumanCron.Cron;
using HumanCron.Cron.Days;

namespace HumanCron.Validation;

/// <summary>
/// Computes the smallest gap between two runs of a schedule, for <see cref="MinIntervalFloor"/>. Never longer than the real
/// gap, because a limit may refuse too much, but must not let a schedule through that runs too often.
/// </summary>
internal static class TightestGapCalculator
{
    /// <summary>The years to measure when a schedule does not name its only year</summary>
    private const int FirstYear = 2000;
    private const int LastYear = 2428;

    /// <summary>
    /// The smallest real gap between two runs of a compiled schedule, measured on the clock. Clock changes do
    /// not count. TimeSpan.MaxValue when it runs at most once.
    /// </summary>
    internal static TimeSpan Calculate(CronSchedule schedule) => Calculate(schedule, RunDays(schedule));

    /// <summary>
    /// The smallest gap between two runs of a schedule that runs only on some of its dates, because it skips weeks or
    /// months. TimeSpan.MaxValue when there is at most one run.
    /// </summary>
    /// <param name="schedule">The times of day</param>
    /// <param name="dates">The dates it really runs on, in order</param>
    internal static TimeSpan Calculate(CronSchedule schedule, IEnumerable<DateOnly> dates) =>
        Calculate(schedule, dates.Select(date => date.DayNumber));

    private static TimeSpan Calculate(CronSchedule schedule, IEnumerable<int> runDays)
    {
        var seconds = schedule.Seconds.Values(0, 59);
        var minutes = schedule.Minutes.Values(0, 59);
        var hours = schedule.Hours.Values(0, 23);

        // A run is followed by the next second, or by the first second of the next minute, and so on up to
        // the first run of the next day.
        var minuteSpan = TimeSpan.FromSeconds(seconds[^1] - seconds[0]);
        var hourSpan = TimeSpan.FromMinutes(minutes[^1] - minutes[0]) + minuteSpan;
        var daySpan = TimeSpan.FromHours(hours[^1] - hours[0]) + hourSpan;

        TimeSpan?[] gaps =
        [
            TimeSpan.FromSeconds(1) * SmallestDifference(seconds),
            TimeSpan.FromMinutes(1) * SmallestDifference(minutes) - minuteSpan,
            TimeSpan.FromHours(1) * SmallestDifference(hours) - hourSpan,
            TimeSpan.FromDays(1) * SmallestDifference(runDays) - daySpan
        ];

        return gaps.Min() ?? TimeSpan.MaxValue;
    }

    /// <summary>
    /// The numbers of the days it runs on. The calendar repeats after 400 years, and the years after that show
    /// the gap from the last run to the first run of the next round.
    /// </summary>
    private static IEnumerable<int> RunDays(CronSchedule schedule)
    {
        var firstYear = schedule.Year ?? FirstYear;
        var lastYear = schedule.Year ?? LastYear;
        var dates = schedule.FireDates(firstYear, lastYear);
        if (schedule.Day is NearestWeekday nearest)
        {
            // Quartz runs the weekday nearest the 31st on the last weekday of shorter months, Hangfire skips
            // them. Counting those runs for every scheduler can only make the gap shorter.
            dates = dates.Union((schedule with { Day = new LastWeekday() }).FireDates(firstYear, lastYear)
                .Where(date => DateTime.DaysInMonth(date.Year, date.Month) < nearest.Day)).Order();
        }

        return dates.Select(date => date.DayNumber);
    }

    /// <summary>
    /// The smallest difference between neighbors in a sorted list, or null when there is only one value
    /// </summary>
    private static int? SmallestDifference(IEnumerable<int> sortedValues)
    {
        int? smallest = null;
        int? previous = null;
        foreach (var value in sortedValues)
        {
            if (value - previous is { } difference && !(difference >= smallest))
            {
                smallest = difference;
                if (difference == 1)
                {
                    break;
                }
            }

            previous = value;
        }

        return smallest;
    }
}
