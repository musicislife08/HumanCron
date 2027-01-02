using HumanCron.Cron;
using HumanCron.Cron.Days;
using HumanCron.Models.Internal;
using HumanCron.Utilities;

namespace HumanCron.Tests.Cron;

/// <summary>
/// How often something runs on average per day, over 28 years. Compares what a phrase asks for with what a
/// suggestion would run, without using the compiler for the request.
/// </summary>
internal static class RunRate
{
    private const double DaysPerYear = 365.25;

    public static double Of(CronSchedule schedule) =>
        schedule.SampleDates().Count() / SampledDays(schedule.Year) *
        schedule.Hours.Values(0, 23).Count * schedule.Minutes.Values(0, 59).Count * schedule.Seconds.Values(0, 59).Count;

    public static double Asked(ScheduleSpec spec)
    {
        // Whole weeks and years can keep their weekday or month, so a weekday or month says which one it is.
        // It does not make them run less often.
        var days = spec.Interval * (spec.Unit switch
        {
            IntervalUnit.Hours => 1 / 24d,
            IntervalUnit.Days => 1,
            IntervalUnit.Weeks => 7,
            _ => 0
        });
        if (days is > 360 and < 370)
        {
            spec = spec with
            {
                Interval = 1, Unit = IntervalUnit.Years,
                DayOfWeek = null, DayPattern = null, DayOfWeekList = null, DayOfWeekStart = null, DayOfWeekEnd = null
            };
        }
        else if (spec is { Unit: IntervalUnit.Months } && spec.Interval % 12 == 0)
        {
            spec = spec with { Interval = spec.Interval / 12, Unit = IntervalUnit.Years };
        }
        else if (days >= 7 && days % 7 == 0 && spec.DayStep is null)
        {
            spec = spec with { Interval = (int)days / 7, Unit = IntervalUnit.Weeks };
        }

        var hours = Count(spec.HourList, spec.HourStart, spec.HourEnd, 24) - (spec.EndsOnTheHour ? 1 : 0);
        var minutes = Count(spec.MinuteList, spec.MinuteStart, spec.MinuteEnd, 60);

        // "every 45 minutes between 10 and 20 of each hour" states its runs in each hour
        if (spec is { Unit: IntervalUnit.Minutes, MinuteStart: { } from, MinuteEnd: { } to })
        {
            return RangeValues.Expand(from, to, spec.Interval, 60).Count * (hours ?? 24) * DaysPerDay(spec, new EveryDay(), new AnyValue());
        }

        // Below its own unit a clause adds runs, above it a clause limits when the interval counts.
        var runs = spec.Unit switch
        {
            IntervalUnit.Seconds => 86400 * (hours ?? 24) / 24d * (minutes ?? 60) / 60d,
            IntervalUnit.Minutes => 1440 * (hours ?? 24) / 24d * (minutes ?? 60) / 60d,
            IntervalUnit.Hours => (hours ?? 24) * (minutes ?? 1),
            _ => (hours ?? 1) * (minutes ?? 1)
        };

        // "every 3 days between the 1st and 15th": the range already counts only the days of the step
        var interval = spec.DayStep is null ? spec.Interval : 1;

        return runs / interval * spec.Unit switch
        {
            IntervalUnit.Weeks => DaysPerDay(spec, new DaysOfWeek([DayOfWeek.Sunday]), new AnyValue()),
            IntervalUnit.Months => DaysPerDay(spec, new DaysOfMonth(new ValueList([1])), new AnyValue()),
            IntervalUnit.Years => DaysPerDay(spec, new DaysOfMonth(new ValueList([1])), new ValueList([1])),
            _ => DaysPerDay(spec, new EveryDay(), new AnyValue())
        };
    }

    private static double DaysPerDay(ScheduleSpec spec, DayRule defaultDay, CronField defaultMonths)
    {
        var any = new AnyValue();
        var days = DayRuleReader.OfMonth(spec).Concat(DayRuleReader.OfWeek(spec)).DefaultIfEmpty(defaultDay).ToList();
        var months = spec.Month switch
        {
            MonthSpecifier.Single single => new ValueList([single.Month]),
            MonthSpecifier.Range range => new Step(range.Start, range.End, 1),
            MonthSpecifier.List list => new ValueList(list.Months),
            _ => defaultMonths
        };

        // A day of the month and a weekday together: the days that are both
        return days.Select(day => new CronSchedule(any, any, any, months, day, spec.Year).SampleDates())
            .Aggregate((first, second) => first.Intersect(second)).Count() / SampledDays(spec.Year);
    }

    private static double SampledDays(int? year) => year is null ? 28 * DaysPerYear : DaysPerYear;

    private static int? Count(IReadOnlyList<int>? list, int? start, int? end, int size) =>
        list?.Count ?? (start is { } first && end is { } last ? RangeValues.Expand(first, last, 1, size).Count : null);
}
