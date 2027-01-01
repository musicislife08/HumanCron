using HumanCron.Cron;
using HumanCron.Cron.Days;
using HumanCron.Models.Internal;

namespace HumanCron.Tests.Cron;

/// <summary>
/// How often a phrase asks to run, with the changes that the design decides itself already made. What is left of the
/// difference to the real schedule is up to the relaxer.
/// </summary>
internal static class RelaxedRate
{
    public static double Asked(ScheduleSpec spec, CronDialect dialect)
    {
        var weekdays = DayRuleReader.OfWeek(spec);
        var hasDay = DayRuleReader.OfMonth(spec).Count > 0;

        // A 31st is the last day of shorter months
        spec = spec with
        {
            DayOfMonth = spec.DayOfMonth > 28 ? 28 : spec.DayOfMonth,
            DayList = spec.DayList?.Select(day => Math.Min(day, 28)).Distinct().ToList()
        };

        // Seconds on Unix are at most every minute
        if (spec is { Unit: IntervalUnit.Seconds, Interval: < 60 } && dialect.Seconds == SecondsField.None)
        {
            spec = spec with { Interval = 1, Unit = IntervalUnit.Minutes };
        }

        // Several years are every year
        if (spec is { Unit: IntervalUnit.Years } or { Unit: IntervalUnit.Months, Interval: >= 12 })
        {
            spec = spec with { Interval = 1, Unit = IntervalUnit.Years };
        }

        // Once in each month that the phrase names
        if (spec is { Unit: IntervalUnit.Months, Month: not MonthSpecifier.None })
        {
            spec = spec with { Interval = 1 };
        }

        // Days step through a range and start again each month. Whole weeks on a weekday are that weekday instead.
        if (spec is { Unit: IntervalUnit.Hours, DayStart: not null } && spec.Interval % 24 == 0)
        {
            spec = spec with { Interval = spec.Interval / 24, Unit = IntervalUnit.Days, DayStep = spec.Interval / 24 };
        }

        if (spec is { Unit: IntervalUnit.Days, DayStart: not null } && spec.Interval % 7 == 0 && weekdays.Count > 0)
        {
            spec = spec with { Interval = spec.Interval / 7, Unit = IntervalUnit.Weeks, DayStep = null };
        }

        // The rate of a week, because RunRate takes 52 weeks for a year, which would make the weekdays one day
        var weeks = 1;
        if (spec.Unit == IntervalUnit.Weeks)
        {
            (weeks, spec) = (spec.Interval, spec with { Interval = 1 });
        }

        return RunRate.Asked(spec switch
        {
            // "every month on monday" is once a month
            { Unit: IntervalUnit.Months or IntervalUnit.Years } when !hasDay => WithoutWeekdays(spec),
            // A date wins over a weekday
            _ when hasDay && spec.DayStart is null => WithoutWeekdays(spec),
            // So does a range of days. Without Monday to Friday, all of its days are left.
            { Unit: not IntervalUnit.Weeks, DayStart: not null } when weekdays is [{ Days.Count: 5 }] => WithoutWeekdays(spec),
            // Weeks start on Sunday
            { Unit: IntervalUnit.Weeks, DayStart: not null } when weekdays.Count == 0 => spec with { DayOfWeek = DayOfWeek.Sunday },
            _ => spec
        } with { Year = null }) / weeks;
    }

    private static ScheduleSpec WithoutWeekdays(ScheduleSpec spec) => spec with
    {
        DayOfWeek = spec.IsLastDayOfWeek || spec.NthOccurrence.HasValue ? spec.DayOfWeek : null,
        DayPattern = null, DayOfWeekList = null, DayOfWeekStart = null, DayOfWeekEnd = null
    };
}
