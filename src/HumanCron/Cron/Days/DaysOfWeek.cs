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
    /// The day on which a counted week starts. That is Sunday, as in cron. With both Saturday and Sunday it is Monday, so that they are one weekend at the
    /// end of their week. A weekend that goes on into Monday starts its week itself: Friday for Friday to Monday.
    /// </summary>
    public DayOfWeek StartOfCountedWeek()
    {
        if (!Days.Contains(DayOfWeek.Saturday) || !Days.Contains(DayOfWeek.Sunday))
        {
            return DayOfWeek.Sunday;
        }

        // All seven days have no first one
        if (!Days.Contains(DayOfWeek.Monday) || Days.Count == 7)
        {
            return DayOfWeek.Monday;
        }

        var start = DayOfWeek.Saturday;
        while (Days.Contains(start - 1))
        {
            start--;
        }

        return start;
    }

    /// <summary>
    /// The same days, named in the order of a week that starts on the given day
    /// </summary>
    public DaysOfWeek InOrderFrom(DayOfWeek weekStart) => new(Days.OrderBy(day => ((int)day - (int)weekStart + 7) % 7).ToList());

    // Records compare lists by reference, so the weekdays are compared here.
    public bool Equals(DaysOfWeek? other) => other is not null && Days.SequenceEqual(other.Days);

    public override int GetHashCode() => Days.Aggregate(0, HashCode.Combine);
}
