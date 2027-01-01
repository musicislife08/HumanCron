using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron.Days;

/// <summary>
/// Chosen days of the month together with the last day, such as the 15th and the last day
/// </summary>
/// <param name="Days">At least one day that every month of the schedule has, sorted</param>
internal sealed record DaysAndLastDay(IReadOnlyList<int> Days) : DayRule
{
    public override IReadOnlyList<int> DaysIn(int year, int month) =>
        Days.Append(DateTime.DaysInMonth(year, month)).Distinct().ToList();

    // Records compare lists by reference, so the days are compared here.
    public bool Equals(DaysAndLastDay? other) => other is not null && Days.SequenceEqual(other.Days);

    public override int GetHashCode() => Days.Aggregate(0, HashCode.Combine);
}
