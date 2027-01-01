using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron.Days;

/// <summary>
/// Every occurrence of the chosen weekdays
/// </summary>
/// <param name="Days">At least one weekday, sorted from Sunday</param>
internal sealed record DaysOfWeek(IReadOnlyList<DayOfWeek> Days) : DayRule
{
    public override IReadOnlyList<int> DaysIn(int year, int month) =>
        Enumerable.Range(1, DateTime.DaysInMonth(year, month))
            .Where(day => Days.Contains(new DateOnly(year, month, day).DayOfWeek))
            .ToList();

    // Records compare lists by reference, so the weekdays are compared here.
    public bool Equals(DaysOfWeek? other) => other is not null && Days.SequenceEqual(other.Days);

    public override int GetHashCode() => Days.Aggregate(0, HashCode.Combine);
}
