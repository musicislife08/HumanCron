using HumanCron.Cron.Days;
using HumanCron.Models.Internal;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron.Relaxed;

/// <summary>
/// A range of days as a phrase names it, such as the 25th to the 5th, and the weekdays it asks for among them
/// </summary>
/// <param name="Rule">All dates of the range</param>
/// <param name="Dates">The same dates in the order of the range: the 25th to the 5th starts with the 25th</param>
/// <param name="Weekdays">The weekdays, starting with the one that the phrase names first. Empty when it names none.</param>
internal sealed record DayRange(DaysOfMonth Rule, IReadOnlyList<int> Dates, IReadOnlyList<DayOfWeek> Weekdays)
{
    private const int LongestMonth = 31;

    public static DayRange Of(ScheduleSpec spec)
    {
        var start = spec.DayStart!.Value;
        var length = (spec.DayEnd!.Value - start + LongestMonth) % LongestMonth + 1;
        IReadOnlyList<DayOfWeek> weekdays = [];
        if (DayRuleReader.OfWeek(spec) is [{ Days: var named }])
        {
            var first = IntervalRelaxer.FirstWeekday(spec);
            weekdays = named.OrderBy(day => ((int)day - (int)first + 7) % 7).ToList();
        }

        return new DayRange(
            (DaysOfMonth)DayRuleReader.OfMonth(spec with { DayStep = null })[0],
            Enumerable.Range(start - 1, length).Select(day => day % LongestMonth + 1).ToList(),
            weekdays);
    }

    /// <summary>
    /// The days that the phrase allows: the weekdays among the dates, or all dates when it names no weekday
    /// </summary>
    public DayRule Allowed => Weekdays.Count == 0 ? Rule : On(Rule, Weekdays);

    /// <summary>
    /// Chosen weekdays on chosen dates
    /// </summary>
    public static WeekdaysOnDates On(DaysOfMonth dates, IEnumerable<DayOfWeek> weekdays) => new(dates, weekdays.Order().ToList());

    /// <summary>
    /// Dates from a range, so that a missing 31st simply ends the month
    /// </summary>
    public static DaysOfMonth On(IEnumerable<int> dates) => new(new ValueList(dates.Distinct().Order().ToList()), IsWrappedRange: true);
}
