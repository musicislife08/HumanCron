using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron.Days;

/// <summary>
/// Chosen days of the month together with the last day, such as the 15th and the last day
/// </summary>
/// <param name="Days">At least one day, sorted. Shorter months skip the days they do not have.</param>
internal sealed record DaysAndLastDay(IReadOnlyList<int> Days) : DayRule
{
    public override IReadOnlyList<int> DaysIn(int year, int month)
    {
        var length = DateTime.DaysInMonth(year, month);
        return Days.Where(day => day < length).Append(length).ToList();
    }

    // Records compare lists by reference, so the days are compared here.
    public bool Equals(DaysAndLastDay? other) => other is not null && Days.SequenceEqual(other.Days);

    public override int GetHashCode() => Days.Aggregate(0, HashCode.Combine);
}
