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
    /// <summary>
    /// Whether they are written as one range, such as "MON-FRI", so that a text can be written the same way. Makes no difference for the days.
    /// </summary>
    public bool IsRange { get; init; }

    public override IReadOnlyList<int> DaysIn(int year, int month) =>
        Enumerable.Range(1, DateTime.DaysInMonth(year, month))
            .Where(day => Days.Contains(new DateOnly(year, month, day).DayOfWeek))
            .ToList();

    // Records compare lists by reference, so the weekdays are compared here.
    public bool Equals(DaysOfWeek? other) => other is not null && Days.SequenceEqual(other.Days);

    public override int GetHashCode() => Days.Aggregate(0, HashCode.Combine);
}
