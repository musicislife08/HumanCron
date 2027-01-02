using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron.Days;

/// <summary>
/// Chosen weekdays that fall on chosen dates, such as every Monday from the 1st to the 7th. Only for schedulers where the
/// day of the month and the weekday must both match.
/// </summary>
/// <param name="Dates">The days of the month</param>
/// <param name="Weekdays">At least one weekday, sorted from Sunday</param>
internal sealed record WeekdaysOnDates(DaysOfMonth Dates, IReadOnlyList<DayOfWeek> Weekdays) : DayRule
{
    public override IReadOnlyList<int> DaysIn(int year, int month) =>
        Dates.DaysIn(year, month).Where(day => Weekdays.Contains(new DateOnly(year, month, day).DayOfWeek)).ToList();

    // Records compare lists by reference, so the weekdays are compared here.
    public bool Equals(WeekdaysOnDates? other) => other is not null && Dates == other.Dates && Weekdays.SequenceEqual(other.Weekdays);

    public override int GetHashCode() => HashCode.Combine(Dates, Weekdays.Aggregate(0, HashCode.Combine));
}
