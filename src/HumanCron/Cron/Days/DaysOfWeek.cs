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
    /// The day on which a counted week starts. That is Monday, as in Quartz and RFC 5545. Only when the days go on from Sunday into Monday, they are one
    /// stretch, and the week starts with its first day: Friday for Friday to Monday.
    /// </summary>
    public DayOfWeek StartOfCountedWeek()
    {
        // All seven days are no stretch with a first day
        if (!Days.Contains(DayOfWeek.Sunday) || !Days.Contains(DayOfWeek.Monday) || Days.Distinct().Count() == 7)
        {
            return DayOfWeek.Monday;
        }

        var start = DayOfWeek.Sunday;
        while (Days.Contains(Before(start)))
        {
            start = Before(start);
        }

        return start;
    }

    private static DayOfWeek Before(DayOfWeek day) => (DayOfWeek)(((int)day + 6) % 7);

    /// <summary>
    /// The same days, named in the order of a week that starts on the given day
    /// </summary>
    public DaysOfWeek InOrderFrom(DayOfWeek weekStart) => new(Days.OrderBy(day => ((int)day - (int)weekStart + 7) % 7).ToList());

    // Records compare lists by reference, so the weekdays are compared here.
    public bool Equals(DaysOfWeek? other) => other is not null && Days.SequenceEqual(other.Days);

    public override int GetHashCode() => Days.Aggregate(0, HashCode.Combine);
}
