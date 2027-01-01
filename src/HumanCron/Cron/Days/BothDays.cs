using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron.Days;

/// <summary>
/// The days of a rule that also fit another rule, such as the last day of the month when it is a Monday. Only read from cron text. No
/// phrase has words for it. Dates with weekdays are <see cref="WeekdaysOnDates"/>.
/// </summary>
/// <param name="Day">The rule that names the day</param>
/// <param name="Limit">What that day must also be</param>
internal sealed record BothDays(DayRule Day, DayRule Limit) : DayRule
{
    public override IReadOnlyList<int> DaysIn(int year, int month) => Day.DaysIn(year, month).Intersect(Limit.DaysIn(year, month)).ToList();
}
