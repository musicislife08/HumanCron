using HumanCron.Cron.Days;
using HumanCron.Models.Internal;
using System;
using System.Linq;

namespace HumanCron.Cron.Relaxed;

/// <summary>
/// Runs something inside a range of days, such as the 1st to the 15th, about as often as a weekday or a longer interval
/// would occur there
/// </summary>
internal static class DayRangeRelaxer
{
    private const int LongestMonth = 31;

    /// <summary>
    /// Replaces the weekdays, and an interval of a day or more, with evenly spaced days of the range
    /// </summary>
    public static ScheduleSpec Spread(ScheduleSpec spec)
    {
        // 7 days or 168 hours on Monday are every Monday
        if (DayRuleReader.OfWeek(spec).Count > 0 && IntervalUnits.InLargestUnit(spec) is { Unit: IntervalUnit.Weeks } weekly)
        {
            spec = weekly;
        }

        var start = spec.DayStart!.Value;
        var length = (spec.DayEnd!.Value - start + LongestMonth) % LongestMonth + 1;
        var distance = Distance(spec, length);
        var step = Math.Min(IntervalRelaxer.NearestWhole(distance), length);

        // Days in a row are the whole range. Otherwise as many as it should run on, so that 14 days are not the 1st, 15th and 29th.
        var count = step == 1
            ? length
            : Math.Min((length + step - 1) / step, IntervalRelaxer.NearestWhole(Math.Max(length / distance, 1)));
        var spread = spec with
        {
            DayEnd = (start - 1 + (count - 1) * step) % LongestMonth + 1,
            DayStep = count == 1 || step == 1 ? null : step
        };

        if (spec.Unit is IntervalUnit.Months or IntervalUnit.Years || IntervalAdvice.Days(spec) < 1)
        {
            return spread;
        }

        // Longer than the range: once in the range, but not in every month
        return distance > length
            ? IntervalRelaxer.InMonths(spread, distance / length * IntervalAdvice.Days(IntervalRelaxer.Monthly))
            : spread with { Interval = 1, Unit = IntervalUnit.Days };
    }

    /// <summary>
    /// The average number of days between two days it should run on, counting only days of the range
    /// </summary>
    private static double Distance(ScheduleSpec spec, int length)
    {
        var weekdays = DayRuleReader.OfWeek(spec).FirstOrDefault()?.Days.Count;
        var weekdaysOnly = 7d / (weekdays ?? 7);

        return spec.Unit switch
        {
            IntervalUnit.Weeks => 7d * spec.Interval / (weekdays ?? 1),
            IntervalUnit.Months or IntervalUnit.Years => weekdaysOnly,
            // "every 14 days between the 1st and 7th" starts again on the 1st of each month
            IntervalUnit.Days => length * weekdaysOnly / Math.Ceiling((double)length / spec.Interval),
            _ => Math.Max(IntervalAdvice.Days(spec), 1) * weekdaysOnly
        };
    }
}
