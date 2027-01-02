using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron.Days;

/// <summary>
/// Every day of the month
/// </summary>
internal sealed record EveryDay : DayRule
{
    public override IReadOnlyList<int> DaysIn(int year, int month) =>
        Enumerable.Range(1, DateTime.DaysInMonth(year, month)).ToList();
}
