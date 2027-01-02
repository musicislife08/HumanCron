using System;
using System.Collections.Generic;

namespace HumanCron.Cron.Days;

/// <summary>
/// The Monday to Friday nearest a day, without leaving the month.
/// </summary>
/// <param name="Day">1 to 31</param>
/// <param name="MovesMissingDayToLastWeekday">
/// Whether a month without that day uses its last weekday, as Quartz does. Otherwise it is skipped, as in Hangfire.
/// </param>
internal sealed record NearestWeekday(int Day, bool MovesMissingDayToLastWeekday = false) : DayRule
{
    public override IReadOnlyList<int> DaysIn(int year, int month)
    {
        var length = DateTime.DaysInMonth(year, month);
        if (Day > length)
        {
            return MovesMissingDayToLastWeekday ? new LastWeekday().DaysIn(year, month) : [];
        }

        return new DateOnly(year, month, Day).DayOfWeek switch
        {
            DayOfWeek.Saturday => [Day == 1 ? 3 : Day - 1],
            DayOfWeek.Sunday => [Day == length ? Day - 2 : Day + 1],
            _ => [Day]
        };
    }
}
