using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron.Days;

/// <summary>
/// Every occurrence of the chosen weekdays
/// </summary>
/// <param name="Days">At least one weekday, sorted from Sunday unless they are put in order for naming them</param>
internal sealed record DaysOfWeek(IReadOnlyList<DayOfWeek> Days) : DayRule
{
    public override IReadOnlyList<int> DaysIn(int year, int month) =>
        Enumerable.Range(1, DateTime.DaysInMonth(year, month))
            .Where(day => Days.Contains(new DateOnly(year, month, day).DayOfWeek))
            .ToList();

    /// <summary>
    /// The day on which a week has to start so that Saturday and Sunday stay together, with the weekdays next to them: Saturday for a
    /// weekend, Friday for Friday to Monday. Sunday, as in cron, when the days have no such row.
    /// </summary>
    public DayOfWeek StartOfWeekendRow()
    {
        var starts = Days.Where(day => !Days.Contains((DayOfWeek)(((int)day + 6) % 7))).ToList();
        return Days.Contains(DayOfWeek.Saturday) && Days.Contains(DayOfWeek.Sunday) && starts is [var start] ? start : DayOfWeek.Sunday;
    }

    /// <summary>
    /// The same days, named in the order of a week that starts on the given day
    /// </summary>
    public DaysOfWeek InOrderFrom(DayOfWeek weekStart) => new(Days.OrderBy(day => ((int)day - (int)weekStart + 7) % 7).ToList());

    // Records compare lists by reference, so the weekdays are compared here.
    public bool Equals(DaysOfWeek? other) => other is not null && Days.SequenceEqual(other.Days);

    public override int GetHashCode() => Days.Aggregate(0, HashCode.Combine);
}
