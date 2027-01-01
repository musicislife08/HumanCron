using HumanCron.Cron.Days;
using HumanCron.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron.Relaxed;

/// <summary>
/// Says when a schedule runs, for warnings: "every year on April 10 at 9am". Written from the schedule itself and not
/// from the phrase, so that it is true whatever was changed.
/// </summary>
internal static class ScheduleDescription
{
    /// <summary>More times of day than this are described by their first, last and distance</summary>
    private const int LongestTimeList = 6;

    /// <param name="schedule">The schedule</param>
    /// <param name="namesMidnight">Whether to name the time when it only runs at midnight, which is what cron fills in</param>
    public static string Describe(CronSchedule schedule, bool namesMidnight)
    {
        var days = Days(schedule);
        var times = Times(schedule);
        if (times.StartsWith("at ", StringComparison.Ordinal) && !RunsSeveralTimesAnHour(schedule) && schedule.Hours.Values(0, 23).Count < 24)
        {
            return (times == "at 12am" && !namesMidnight ? days : $"{days} {times}") + Restart(schedule);
        }

        return days == "every day" ? times : $"{times}, {days}{Restart(schedule)}";
    }

    /// <summary>
    /// Where a step through the days of the month starts again. Goes last, so that the time stays next to the days.
    /// </summary>
    private static string Restart(CronSchedule schedule)
    {
        if (StepThroughDays(schedule) is not { } step)
        {
            return "";
        }

        var restart = $", starting again on the {PhraseText.Ordinal(step.Start)} of each month";
        return schedule.Day is WeekdaysOnDates both ? $"{restart}, and only on {Weekdays(both.Weekdays)}" : restart;
    }

    private static Step? StepThroughDays(CronSchedule schedule)
    {
        var dates = schedule.Day is WeekdaysOnDates both ? both.Dates : schedule.Day as DaysOfMonth;
        return dates?.Days is Step { Interval: > 1 } step && step.Values(1, 31).Count > 2 ? step : null;
    }

    private static string Days(CronSchedule schedule)
    {
        var months = schedule.Months.Values(1, 12);
        var monthNames = PhraseText.JoinWithAnd(months.Select(PhraseText.MonthName).ToList());
        var inMonths = months.Count == 12 ? "" : $" in {monthNames}";
        var inYear = schedule.Year is { } year ? $" in {year:0000}" : "";
        if (EveryDayOrWeekday(schedule.Day) is { } every)
        {
            return $"{every}{inMonths}{inYear}";
        }

        if (StepThroughDays(schedule) is { } step)
        {
            var until = step.End is { } last and < 31 ? $" until the {PhraseText.Ordinal(last)}" : "";
            return $"every {step.Interval} days{until}{inMonths}{inYear}";
        }

        if (schedule.Day is WeekdaysOnDates both)
        {
            return $"every {Weekdays(both.Weekdays)} that falls on the {Runs(both.Dates.Days.Values(1, 31), PhraseText.Ordinal)} of " +
                   (months.Count == 12 ? "every month" : monthNames) + inYear;
        }

        var everyYear = schedule.Year is null ? "every year " : "";
        if (months is [var month] && schedule.Day is DaysOfMonth days && days.Days.Values(1, 31) is [var day])
        {
            return $"{everyYear}on {PhraseText.MonthName(month)} {day}{inYear}";
        }

        return months.Count == 12
            ? $"on {NamedDay(schedule.Day)} of every month{OnlyWhereItOccurs(schedule.Day)}{inYear}"
            : $"{everyYear}on {NamedDay(schedule.Day)} of {monthNames}{inYear}";
    }

    private static string? EveryDayOrWeekday(DayRule rule) => rule switch
    {
        EveryDay => "every day",
        DaysOfWeek { Days.Count: 7 } => "every day",
        DaysOfWeek weekdays => $"every {Weekdays(weekdays.Days)}",
        _ => null
    };

    private static string Weekdays(IReadOnlyList<DayOfWeek> days) =>
        days is [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday]
            ? "Monday to Friday"
            : PhraseText.JoinWithAnd(days.Select(day => $"{day}").ToList());

    private static string NamedDay(DayRule rule) => rule switch
    {
        DaysOfMonth days => $"the {Runs(days.Days.Values(1, 31), PhraseText.Ordinal)}",
        DaysAndLastDay days => $"the {Runs(days.Days, PhraseText.Ordinal)} and the last day",
        LastDay { DaysBefore: 0 } => "the last day",
        LastDay last => $"the {PhraseText.Ordinal(last.DaysBefore + 1)} to last day",
        LastWeekday => "the last day from Monday to Friday",
        LastDayOfWeek last => $"the last {last.Day}",
        NearestWeekday { Day: 1 } => "the first day from Monday to Friday",
        NearestWeekday nearest => $"the day from Monday to Friday nearest the {PhraseText.Ordinal(nearest.Day)}",
        NthWeekday nth => $"the {PhraseText.Ordinal(nth.Nth)} {nth.Day}",
        WeekdaysInWeeks weeks => $"the {PhraseText.JoinWithAnd(weeks.Weeks.Select(PhraseText.Ordinal).ToList())} {Names(weeks.Days)}",
        _ => throw new InvalidOperationException($"Unknown day rule: {rule.GetType().Name}")
    };

    private static string OnlyWhereItOccurs(DayRule rule) =>
        rule is NthWeekday { Nth: 5 } or LastDay { DaysBefore: >= 28 } ? " that has one" : "";

    private static string Times(CronSchedule schedule)
    {
        var hours = Hours(schedule);
        var minutes = schedule.Minutes.Values(0, 59);
        var seconds = schedule.Seconds.Values(0, 59);
        var allDay = hours.Count == 24;
        var first = new TimeOnly(hours[0], minutes[0], seconds[0]);
        var last = new TimeOnly(hours[^1], minutes[^1], seconds[^1]);
        var fromTo = $"from {PhraseText.Time(first)} to {PhraseText.Time(last)}";

        if (!RunsSeveralTimesAnHour(schedule))
        {
            var isOnTheHour = minutes[0] == 0 && seconds[0] == 0;
            return Distance(hours, 24) switch
            {
                _ when allDay => isOnTheHour ? "every hour" : $"at minute {minutes[0]} of every hour",
                { } distance when hours.Count > 1 && isOnTheHour && hours[0] == 0 && hours.Count * distance == 24 => $"every {distance} hours",
                1 when hours.Count > LongestTimeList => $"every hour {fromTo}",
                { } distance when hours.Count > LongestTimeList => $"every {distance} hours {fromTo}",
                _ => $"at {PhraseText.JoinWithAnd(hours.Select(hour => PhraseText.Time(new TimeOnly(hour, minutes[0], seconds[0]))).ToList())}"
            };
        }

        var runsInSeconds = seconds.Count > 1;
        var evenly = runsInSeconds ? Evenly(seconds, "second") : Evenly(minutes, "minute");
        var named = (runsInSeconds, evenly) switch
        {
            (true, null) when minutes.Count == 60 => $"at seconds {Runs(seconds, Number)} of every minute",
            (true, _) when minutes.Count < 60 => $"{evenly ?? $"at seconds {Runs(seconds, Number)}"} in {NameMinutes(minutes)}",
            (false, null) => $"at {NameMinutes(minutes)}",
            _ => null
        };
        var namesMinutes = named is not null && minutes.Count < 60;
        var text = named ?? evenly!;
        if (allDay)
        {
            return namesMinutes ? $"{text} of every hour" : text;
        }

        var spans = InARow(hours).Select(row =>
            $"from {PhraseText.Time(new TimeOnly(row[0], minutes[0], seconds[0]))} to {PhraseText.Time(new TimeOnly(row[^1], minutes[^1], seconds[^1]))}");
        return $"{text}{(namesMinutes ? " of every hour" : "")} {PhraseText.JoinWithAnd(spans.ToList())}";
    }

    /// <summary>
    /// 9, 10 and 17 are two rows: 9 to 10, and 17
    /// </summary>
    private static IReadOnlyList<IReadOnlyList<int>> InARow(IReadOnlyList<int> hours)
    {
        List<List<int>> rows = [];
        foreach (var hour in hours)
        {
            if (rows.Count > 0 && (rows[^1][^1] + 1) % 24 == hour)
            {
                rows[^1].Add(hour);
            }
            else
            {
                rows.Add([hour]);
            }
        }

        return rows;
    }

    private static bool RunsSeveralTimesAnHour(CronSchedule schedule) =>
        schedule.Minutes.Values(0, 59).Count > 1 || schedule.Seconds.Values(0, 59).Count > 1;

    /// <summary>
    /// The hours in the order of a working day: 10pm to 6am starts at 10pm. Only when it runs every day, because on the
    /// 1st alone it runs from midnight to 6am, and again from 10pm.
    /// </summary>
    private static IReadOnlyList<int> Hours(CronSchedule schedule)
    {
        var hours = schedule.Hours.Values(0, 23);
        for (var start = 1; start < hours.Count && schedule.RunsEveryDay; start++)
        {
            List<int> turned = [.. hours.Skip(start), .. hours.Take(start)];
            if (Distance(hours, 24) is null && Distance(turned, 24) is not null)
            {
                return turned;
            }
        }

        return hours;
    }

    /// <summary>
    /// The distance between neighbors when it is always the same, or null
    /// </summary>
    private static int? Distance(IReadOnlyList<int> values, int size)
    {
        var distances = values.Zip(values.Skip(1), (first, second) => (second - first + size) % size).Distinct().ToList();
        return distances is [var distance] ? distance : null;
    }

    /// <summary>
    /// "every 15 minutes", or null when the last run of the hour is not followed by the same distance
    /// </summary>
    private static string? Evenly(IReadOnlyList<int> values, string unit) =>
        values[0] == 0 && Distance(values, 60) is { } distance && values.Count * distance == 60
            ? distance == 1 ? $"every {unit}" : $"every {distance} {unit}s"
            : null;

    private static string NameMinutes(IReadOnlyList<int> minutes) =>
        $"{(minutes.Count == 1 ? "minute" : "minutes")} {Runs(minutes, Number)}";

    private static string Number(int number) => $"{number}";

    /// <summary>
    /// "1st, 3rd and 10th to 15th"
    /// </summary>
    private static string Runs(IReadOnlyList<int> values, Func<int, string> name) =>
        PhraseText.JoinWithAnd(CronFormatHelpers.CompactList(values).Split(',')
            .Select(part => string.Join(" to ", part.Split('-').Select(value => name(int.Parse(value))))).ToList());

    private static string Names(IReadOnlyList<DayOfWeek> days) => PhraseText.JoinWithAnd(days.Select(day => $"{day}").ToList());
}
