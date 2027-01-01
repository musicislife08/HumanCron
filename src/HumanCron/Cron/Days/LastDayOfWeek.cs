using System;
using System.Collections.Generic;

namespace HumanCron.Cron.Days;

/// <summary>
/// The last occurrence of a weekday in the month, such as the last Friday
/// </summary>
internal sealed record LastDayOfWeek(DayOfWeek Day) : DayRule
{
    public override IReadOnlyList<int> DaysIn(int year, int month)
    {
        var length = DateTime.DaysInMonth(year, month);
        var daysAfterLast = ((int)new DateOnly(year, month, length).DayOfWeek - (int)Day + 7) % 7;
        return [length - daysAfterLast];
    }
}
