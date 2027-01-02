using System;
using System.Collections.Generic;

namespace HumanCron.Cron.Days;

/// <summary>
/// The last Monday to Friday of the month
/// </summary>
internal sealed record LastWeekday : DayRule
{
    public override IReadOnlyList<int> DaysIn(int year, int month) =>
        new NearestWeekday(DateTime.DaysInMonth(year, month)).DaysIn(year, month);
}
