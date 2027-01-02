using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron.Days;

/// <summary>
/// Chosen days of the month, 1 to 31. Shorter months skip the days they do not have.
/// </summary>
/// <param name="Days">The days. A range such as "the 1st to 31st" is a <see cref="Step"/>.</param>
/// <param name="IsWrappedRange">
/// True when the days are listed but come from a range, such as the 25th to the 5th, which continues in the next month. A
/// range simply ends with the month, so nobody expects a run on the 31st in every month.
/// </param>
internal sealed record DaysOfMonth(CronField Days, bool IsWrappedRange = false) : DayRule
{
    public override IReadOnlyList<int> DaysIn(int year, int month)
    {
        var length = DateTime.DaysInMonth(year, month);
        return Days.Values(1, 31).Where(day => day <= length).ToList();
    }
}
