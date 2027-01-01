using System;
using System.Collections.Generic;

namespace HumanCron.Cron.Days;

/// <summary>
/// The Monday to Friday nearest a day, without leaving the month.
/// Months without that day are skipped here, as Hangfire does. Quartz uses their last weekday instead.
/// </summary>
/// <param name="Day">1 to 31</param>
internal sealed record NearestWeekday(int Day) : DayRule
{
    public override IReadOnlyList<int> DaysIn(int year, int month)
    {
        var length = DateTime.DaysInMonth(year, month);
        if (Day > length)
        {
            return [];
        }

        return new DateOnly(year, month, Day).DayOfWeek switch
        {
            DayOfWeek.Saturday => [Day == 1 ? 3 : Day - 1],
            DayOfWeek.Sunday => [Day == length ? Day - 2 : Day + 1],
            _ => [Day]
        };
    }
}
