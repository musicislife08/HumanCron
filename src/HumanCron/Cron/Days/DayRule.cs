using System.Collections.Generic;

namespace HumanCron.Cron.Days;

/// <summary>
/// Which days of a month a schedule runs on. A schedule has one rule, because schedulers disagree about
/// what a day of the month together with a weekday means.
/// </summary>
internal abstract record DayRule
{
    /// <summary>
    /// The days of this month, sorted. Empty when the month does not have the day.
    /// </summary>
    public abstract IReadOnlyList<int> DaysIn(int year, int month);
}
