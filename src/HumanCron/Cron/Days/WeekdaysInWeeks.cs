using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron.Days;

/// <summary>
/// Chosen weekdays in chosen weeks of the month, such as the 1st and 3rd Monday. Only for schedulers where the day of
/// the month and the weekday must both match.
/// </summary>
/// <param name="Weeks">1 to 4, sorted. Week 1 is days 1 to 7, whatever weekday the month starts on.</param>
/// <param name="Days">At least one weekday, sorted from Sunday</param>
internal sealed record WeekdaysInWeeks(IReadOnlyList<int> Weeks, IReadOnlyList<DayOfWeek> Days) : DayRule
{
    /// <summary>
    /// The days of the month that these weeks cover
    /// </summary>
    public IReadOnlyList<int> DaysOfMonth => Weeks.SelectMany(week => Enumerable.Range(week * 7 - 6, 7)).ToList();

    public override IReadOnlyList<int> DaysIn(int year, int month) =>
        DaysOfMonth.Where(day => Days.Contains(new DateOnly(year, month, day).DayOfWeek)).ToList();

    // Records compare lists by reference, so the values are compared here.
    public bool Equals(WeekdaysInWeeks? other) =>
        other is not null && Weeks.SequenceEqual(other.Weeks) && Days.SequenceEqual(other.Days);

    public override int GetHashCode() => HashCode.Combine(Weeks.Aggregate(0, HashCode.Combine), Days.Aggregate(0, HashCode.Combine));
}
