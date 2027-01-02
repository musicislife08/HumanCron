using HumanCron.Cron.Days;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Exactly when something runs, independent of any scheduler. It runs on the days of <see cref="Day"/> in
/// the chosen months, at every combination of the hours, minutes and seconds.
/// Record equality compares the written form. Use <see cref="HasSameFireTimes"/> to compare the meaning.
/// </summary>
/// <param name="Seconds">0-59</param>
/// <param name="Minutes">0-59</param>
/// <param name="Hours">0-23</param>
/// <param name="Months">1-12</param>
/// <param name="Day">The days within those months</param>
/// <param name="Year">The only year it runs in, or null for every year</param>
internal sealed record CronSchedule(
    CronField Seconds, CronField Minutes, CronField Hours, CronField Months, DayRule Day, int? Year)
{
    // Within 28 years every month occurs with every length and every first weekday it can have.
    private const int FirstSampleYear = 2000;
    private const int LastSampleYear = 2027;

    /// <summary>
    /// How many years <see cref="SampleDates"/> covers when the schedule has no year
    /// </summary>
    public const int SampleYears = LastSampleYear - FirstSampleYear + 1;

    /// <summary>
    /// Whether both schedules always run at the same moments, however they are written: "*/30" and "0,30",
    /// or the last day in january and january 31
    /// </summary>
    public bool HasSameFireTimes(CronSchedule other) =>
        Year == other.Year &&
        Seconds.Values(0, 59).SequenceEqual(other.Seconds.Values(0, 59)) &&
        Minutes.Values(0, 59).SequenceEqual(other.Minutes.Values(0, 59)) &&
        Hours.Values(0, 23).SequenceEqual(other.Hours.Values(0, 23)) &&
        HasSameShortMonthRule(other) &&
        SampleDates().SequenceEqual(other.SampleDates());

    /// <summary>
    /// The same schedule with the days on which this scheduler really runs it. They differ for the weekday nearest
    /// the 29th to 31st in shorter months.
    /// </summary>
    public CronSchedule RunBy(CronDialect dialect) =>
        Day is NearestWeekday nearest
            ? this with { Day = nearest with { MovesMissingDayToLastWeekday = dialect.MovesMissingDayToLastWeekday } }
            : this;

    /// <summary>
    /// The dates it runs on, in order
    /// </summary>
    public IEnumerable<DateOnly> FireDates(int firstYear, int lastYear)
    {
        var months = Months.Values(1, 12);

        // The days only depend on how long a month is and on which weekday it starts, so at most 28 months differ
        Dictionary<(int Length, DayOfWeek First), IReadOnlyList<int>> known = [];
        for (var year = Math.Max(firstYear, Year ?? firstYear); year <= Math.Min(Math.Min(lastYear, Year ?? lastYear), DateOnly.MaxValue.Year); year++)
        {
            foreach (var month in months)
            {
                var kind = (DateTime.DaysInMonth(year, month), new DateOnly(year, month, 1).DayOfWeek);
                if (!known.TryGetValue(kind, out var days))
                {
                    known[kind] = days = Day.DaysIn(year, month);
                }

                foreach (var day in days)
                {
                    yield return new DateOnly(year, month, day);
                }
            }
        }
    }

    /// <summary>
    /// The dates of every kind of year, or of the only year it runs in. Empty when it never runs.
    /// </summary>
    public IEnumerable<DateOnly> SampleDates() => FireDates(Year ?? FirstSampleYear, Year ?? LastSampleYear);

    /// <summary>
    /// The dates that are so many days later. Without a year, they are in the same years as <see cref="SampleDates"/>, so that they can
    /// be compared with those of another schedule.
    /// </summary>
    public IEnumerable<DateOnly> SampleDatesMovedBy(int days) => Year is not null
        ? SampleDates().Select(date => date.AddDays(days))
        : FireDates(FirstSampleYear - 1, LastSampleYear + 1).Select(date => date.AddDays(days)).Where(date => date.Year is >= FirstSampleYear and <= LastSampleYear);

    /// <summary>
    /// Whether it runs on every date of every year, however that is written: every day, or days 1 to 31
    /// </summary>
    public bool RunsEveryDay =>
        Year is null &&
        SampleDates().Count() == new DateOnly(LastSampleYear + 1, 1, 1).DayNumber - new DateOnly(FirstSampleYear, 1, 1).DayNumber;

    /// <summary>
    /// The weekday nearest the 31st is the one rule schedulers treat differently in shorter months, so it is
    /// only the same as itself
    /// </summary>
    private bool HasSameShortMonthRule(CronSchedule other) =>
        (Day is not NearestWeekday { Day: > 28 } && other.Day is not NearestWeekday { Day: > 28 }) || Day == other.Day;
}
