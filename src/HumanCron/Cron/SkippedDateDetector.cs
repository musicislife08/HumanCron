using HumanCron.Cron.Days;
using HumanCron.Models;
using HumanCron.Utilities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Warns when a chosen date or weekday does not occur in some of the months or years of a schedule.
/// A range such as the 1st to the 31st gives no warning, because it simply ends with the month.
/// </summary>
internal static class SkippedDateDetector
{
    /// <param name="schedule">The schedule as the user wrote it</param>
    /// <param name="dialect">Where it runs, because schedulers treat the weekday nearest a missing day differently</param>
    /// <param name="reached">
    /// The first day of every month it runs in, when it skips months or years. Null when it skips none.
    /// </param>
    public static ParseWarning? Detect(CronSchedule schedule, CronDialect dialect, IReadOnlyList<DateOnly>? reached = null)
    {
        var message = schedule.Day switch
        {
            DaysOfMonth { Days: ValueList list, IsWrappedRange: false } =>
                DescribeSkipped(list.Values(1, 31).Select(day => DescribeMissing(schedule, reached, day, PhraseText.Ordinal(day)))),
            LastDay last =>
                DescribeSkipped([DescribeMissing(schedule, reached, last.DaysBefore + 1, $"{PhraseText.Ordinal(last.DaysBefore + 1)} to last day")]),
            NearestWeekday nearest => DescribeMissing(schedule, reached, nearest.Day, PhraseText.Ordinal(nearest.Day)) is { } missing
                ? $"There is {missing}. Those runs " +
                  (dialect.MovesMissingDayToLastWeekday ? "happen on the last weekday of the month instead." : "are skipped.")
                : null,
            NthWeekday nth => DescribeMissingWeekday(schedule, reached, nth),
            _ => null
        };

        return message is null ? null : new ParseWarning(ParseWarningKind.SkipsDates, message);
    }

    private static string? DescribeSkipped(IEnumerable<string?> missing)
    {
        var parts = missing.OfType<string>().ToList();
        return parts.Count == 0 ? null : $"There is {JoinWithAnd(parts)}. Those runs are skipped.";
    }

    /// <summary>
    /// "no 31st in February and April", or null when every month of the schedule has the day
    /// </summary>
    private static string? DescribeMissing(CronSchedule schedule, IReadOnlyList<DateOnly>? reached, int day, string name)
    {
        if (reached is not null)
        {
            return DescribeMissing(reached, day, name);
        }

        // Without a year, a common year shows every month that can be too short.
        var months = schedule.Months.Values(1, 12)
            .Where(month => DateTime.DaysInMonth(schedule.Year ?? 2027, month) < day)
            .Select(MonthName)
            .ToList();
        var exception = day == 29 && schedule.Year is null ? ", except in leap years" : "";

        return months.Count == 0 ? null : $"no {name} in {JoinWithAnd(months)}{exception}";
    }

    /// <summary>
    /// The same when only some months and years count. Every 4 years from a leap year gives no
    /// warning, although 2100 has no February 29: nobody who asks for that needs to hear about it.
    /// </summary>
    private static string? DescribeMissing(IReadOnlyList<DateOnly> reached, int day, string name)
    {
        var missing = reached.Where(month => Length(month) < day && !(month is { Month: 2, Year: var year } && day == 29 && year % 4 == 0)).ToList();
        if (missing.Count == 0)
        {
            return null;
        }

        var leapDay = day == 29
            ? reached.Any(month => month.Month == 2 && Length(month) == 29) ? ", except in leap years" : " in the years this runs"
            : "";
        return $"no {name} in {JoinWithAnd(missing.Select(month => month.Month).Distinct().Order().Select(MonthName).ToList())}{leapDay}";

        static int Length(DateOnly month) => DateTime.DaysInMonth(month.Year, month.Month);
    }

    private static string? DescribeMissingWeekday(CronSchedule schedule, IReadOnlyList<DateOnly>? reached, NthWeekday nth)
    {
        // No month has a 5th Monday in every year, but all months of one given year can have it.
        var months = reached?.Select(month => month.Month).Distinct().ToList() ?? schedule.Months.Values(1, 12);
        if (nth.Nth < 5 || reached?.All(month => nth.DaysIn(month.Year, month.Month).Count > 0) == true || (schedule.Year is not null && schedule.SampleDates().Count() == months.Count))
        {
            return null;
        }

        var name = $"{PhraseText.Ordinal(nth.Nth)} {nth.Day}";
        return months.Count == 1
            ? $"{MonthName(months[0])} does not have a {name} every year. Years without one are skipped."
            : $"Not every month has a {name}. Months without one are skipped.";
    }

    private static string MonthName(int month) => CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(month);

    private static string JoinWithAnd(IReadOnlyList<string> parts) =>
        parts.Count == 1 ? parts[0] : $"{string.Join(", ", parts.SkipLast(1))} and {parts[^1]}";
}
