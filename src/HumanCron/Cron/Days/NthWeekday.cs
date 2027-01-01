using System;
using System.Collections.Generic;

namespace HumanCron.Cron.Days;

/// <summary>
/// One occurrence of a weekday, such as the 3rd Friday
/// </summary>
/// <param name="Day">The weekday</param>
/// <param name="Nth">1 to 5. Months without a 5th occurrence are skipped.</param>
internal sealed record NthWeekday(DayOfWeek Day, int Nth) : DayRule
{
    public override IReadOnlyList<int> DaysIn(int year, int month)
    {
        var daysUntilFirst = ((int)Day - (int)new DateOnly(year, month, 1).DayOfWeek + 7) % 7;
        var day = 1 + daysUntilFirst + (Nth - 1) * 7;
        return day <= DateTime.DaysInMonth(year, month) ? [day] : [];
    }
}
