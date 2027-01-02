using System;
using System.Collections.Generic;

namespace HumanCron.Cron.Days;

/// <summary>
/// The last day of the month, or a day counted back from it
/// </summary>
/// <param name="DaysBefore">0 is the last day, 2 is the 3rd to last day</param>
internal sealed record LastDay(int DaysBefore) : DayRule
{
    public override IReadOnlyList<int> DaysIn(int year, int month)
    {
        var day = DateTime.DaysInMonth(year, month) - DaysBefore;
        return day >= 1 ? [day] : [];
    }
}
