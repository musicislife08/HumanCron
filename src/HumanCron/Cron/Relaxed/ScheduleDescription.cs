using HumanCron.Cron.Days;
using HumanCron.Models.Internal;
using HumanCron.Utilities;
using NodaTime;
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
    /// <param name="late">How much later than the schedule every run is, negative when it is earlier</param>
    public static string Describe(CronSchedule schedule, bool namesMidnight, TimeSpan late = default) =>
        (schedule.Day is EitherDay either
            ? DescribeEither(schedule, either)
            : Combine(Days(schedule), Restart(schedule) + WhereDatesExist(schedule), schedule, namesMidnight)) + Delay(schedule, late);

    /// <summary>
    /// "at 9am, every Friday and also on the 13th of every month". The times come first, because they belong to all days.
    /// </summary>
    private static string DescribeEither(CronSchedule schedule, EitherDay either)
    {
        var days = either.Rules.Select(rule => schedule with { Day = rule })
            .Select(part => Days(part) + Restart(part) + WhereDatesExist(part));
        return $"{Times(schedule)}, {string.Join(" and also ", days)}";
    }

    /// <summary>
    /// Describes a schedule that runs only in some of its days, weeks, months or years: "every 2 weeks on Monday at 9am"
    /// </summary>
    /// <param name="schedule">The days and times, as if it ran in each of them</param>
    /// <param name="interval">2 for every second week</param>
    /// <param name="unit">Days, weeks, months or years</param>
    /// <param name="namesDay">Whether the schedule says which day. Otherwise that depends on when it starts.</param>
    /// <param name="namesMidnight">Whether to name the time when it only runs at midnight</param>
    public static string DescribeEvery(CronSchedule schedule, int interval, IntervalUnit unit, bool namesDay, bool namesMidnight)
    {
        var every = Every(interval, unit);
        var months = schedule.Months.Values(1, 12);
        var monthNames = MonthNames(months);
        var inMonths = months.Count == 12 ? "" : $" in {monthNames}";
        var ofMonths = months.Count == 12 ? "the month" : monthNames;
        var onlyOn = unit != IntervalUnit.Days ? "" : schedule.Day switch
        {
            EveryDay => "",
            DaysOfWeek weekdays => $", but only on {Weekdays(weekdays.Days)}",
            WeekdaysOnDates both => $", but only on each {Weekdays(both.Weekdays)} that falls on the {DateRange(schedule, both.Dates)} of the month",
            _ => $", but only on {NamedDay(schedule)} of the month"
        };
        var days = schedule.Day switch
        {
            _ when !namesDay || unit == IntervalUnit.Days => every + inMonths,
            DaysOfWeek on => $"{every} on {Weekdays(on.Days)}{inMonths}",
            WeekdaysOnDates both => $"{every} on each {Weekdays(both.Weekdays)} that falls on the {DateRange(schedule, both.Dates)} of {ofMonths}",
            DaysOfMonth dates when months is [var month] && Dates(schedule, dates) is [var day] => $"{every} on {PhraseText.MonthName(month)} {day}",
            _ => $"{every} on {NamedDay(schedule)} of {ofMonths}"
        };

        return Combine(days + InYear(schedule), onlyOn + WhereDatesExist(schedule), schedule, namesMidnight, canPassMidnight: false);
    }

    /// <summary>
    /// "every 2 weeks", "every week"
    /// </summary>
    public static string Every(int interval, IntervalUnit unit) =>
        PhraseWriter.Interval(new ScheduleSpec { Interval = interval, Unit = unit, TimeZone = DateTimeZone.Utc });

    /// <param name="days">The days: "every Monday"</param>
    /// <param name="end">What goes last, so that the time stays next to the days</param>
    /// <param name="schedule">The times</param>
    /// <param name="namesMidnight">Whether to name the time when it only runs at midnight</param>
    /// <param name="canPassMidnight">Whether the next day runs too, so that a night can be one window: 10pm to 6am</param>
    private static string Combine(string days, string end, CronSchedule schedule, bool namesMidnight, bool canPassMidnight = true)
    {
        var times = Times(schedule, canPassMidnight);
        if (times.StartsWith("at ", StringComparison.Ordinal) && !RunsSeveralTimesAnHour(schedule) && schedule.Hours.Values(0, 23).Count < 24)
        {
            return (times == "at 12am" && !namesMidnight ? days : $"{days} {times}") + end;
        }

        return days == "every day" ? times : $"{times}, {days}{end}";
    }

    /// <summary>
    /// ", but always 30 minutes earlier, for example at 8:30am instead of 9am"
    /// </summary>
    private static string Delay(CronSchedule schedule, TimeSpan late)
    {
        if (late == TimeSpan.Zero)
        {
            return "";
        }

        var first = new TimeOnly(schedule.Hours.Values(0, 23)[0], schedule.Minutes.Values(0, 59)[0], schedule.Seconds.Values(0, 59)[0]);
        return $", but always {PhraseText.Duration(late)} {(late > TimeSpan.Zero ? "later" : "earlier")}, " +
               $"for example at {ShiftedTime.Create(first, late).Name} instead of {PhraseText.Time(first)}";
    }

    /// <summary>
    /// Where a step through the days of the month starts again
    /// </summary>
    private static string Restart(CronSchedule schedule)
    {
        if (schedule.Day is BothDays both)
        {
            return $", but only when that is {Limit(schedule with { Day = both.Limit })}";
        }

        if (StepThroughDays(schedule) is not { } step)
        {
            return "";
        }

        var restart = $", starting again on the {PhraseText.Ordinal(step.Start)} of each month";
        return schedule.Day is WeekdaysOnDates on ? $"{restart}, and only on {Weekdays(on.Weekdays)}" : restart;
    }

    /// <summary>
    /// "a Monday or Friday", "the 1st to 7th"
    /// </summary>
    private static string Limit(CronSchedule schedule) => schedule.Day is DaysOfWeek weekdays
        ? $"a {JoinWithOr(weekdays.Days.Select(day => $"{day}").ToList())}"
        : NamedDay(schedule);

    private static string JoinWithOr(IReadOnlyList<string> parts) =>
        parts.Count == 1 ? parts[0] : $"{string.Join(", ", parts.SkipLast(1))} or {parts[^1]}";

    /// <summary>
    /// Says that some months do not have all of the named days. A single one in every month is said by <see cref="OnlyWhereItOccurs"/>.
    /// </summary>
    private static string WhereDatesExist(CronSchedule schedule) =>
        schedule.Day is NearestWeekday { MovesMissingDayToLastWeekday: true } nearest && nearest.Day > MonthLengths(schedule)[0] ? ", or the last one of a shorter month"
        : StepThroughDays(schedule) is not null || !LacksDays(schedule) ? ""
        : schedule.Day is DaysOfMonth dates && Dates(schedule, dates).Count > 1 ? ", where these dates exist"
        : schedule.Months.Values(1, 12).Count < 12 ? ", where that day exists"
        : "";

    /// <summary>
    /// Whether a month can lack one of the days that the schedule names
    /// </summary>
    private static bool LacksDays(CronSchedule schedule) => schedule.Day switch
    {
        DaysOfMonth dates => Dates(schedule, dates)[^1] > MonthLengths(schedule)[0],
        NearestWeekday { MovesMissingDayToLastWeekday: false } nearest => nearest.Day > MonthLengths(schedule)[0],
        NthWeekday { Nth: 5 } or LastDay { DaysBefore: >= 28 } => schedule.Year is null || schedule.SampleDates().Count() < schedule.Months.Values(1, 12).Count,
        _ => false
    };

    /// <summary>
    /// The dates without those that never come: a range until the 31st ends on the 30th of April
    /// </summary>
    private static IReadOnlyList<int> Dates(CronSchedule schedule, DaysOfMonth dates)
    {
        var all = dates.Days.Values(1, 31);
        var longest = MonthLengths(schedule)[^1];
        return all[0] > longest ? all : all.Where(date => date <= longest).ToList();
    }

    /// <summary>
    /// How long the months of the schedule can be, the shortest first
    /// </summary>
    private static IReadOnlyList<int> MonthLengths(CronSchedule schedule) => (
        from year in new[] { schedule.Year ?? 2027, schedule.Year ?? 2028 } // a common year and a leap year
        from month in schedule.Months.Values(1, 12)
        select DateTime.DaysInMonth(year, month)).Distinct().Order().ToList();

    private static Step? StepThroughDays(CronSchedule schedule)
    {
        var dates = schedule.Day is WeekdaysOnDates both ? both.Dates : schedule.Day as DaysOfMonth;
        return dates?.Days is Step { Interval: > 1 } step && step.Values(1, 31).Count > 2 ? step : null;
    }

    private static string Days(CronSchedule schedule)
    {
        if (schedule.Day is BothDays limited)
        {
            return Days(schedule with { Day = limited.Day });
        }

        var months = schedule.Months.Values(1, 12);
        var monthNames = MonthNames(months);
        var inMonths = months.Count == 12 ? "" : $" in {monthNames}";
        var inYear = InYear(schedule);
        if (EveryDayOrWeekday(schedule.Day) is { } every)
        {
            return $"{every}{inMonths}{inYear}";
        }

        if (StepThroughDays(schedule) is { } step)
        {
            var until = step.End is { } last and < 31 && last < MonthLengths(schedule)[^1] ? $" until the {PhraseText.Ordinal(last)}" : "";
            return $"every {step.Interval} days{until}{inMonths}{inYear}";
        }

        if (schedule.Day is WeekdaysOnDates both)
        {
            return $"every {Weekdays(both.Weekdays)} that falls on the {DateRange(schedule, both.Dates)} of " +
                   (months.Count == 12 ? "every month" : monthNames) + inYear;
        }

        var everyYear = schedule.Year is null ? "every year " : "";
        if (months is [var month] && schedule.Day is DaysOfMonth days && Dates(schedule, days) is [var day])
        {
            return $"{everyYear}on {PhraseText.MonthName(month)} {day}{inYear}";
        }

        return months.Count == 12
            ? $"on {NamedDay(schedule)} of every month{OnlyWhereItOccurs(schedule)}{inYear}"
            : $"{everyYear}on {NamedDay(schedule)} of {monthNames}{inYear}";
    }

    private static string MonthNames(IReadOnlyList<int> months) => PhraseText.JoinWithAnd(months.Select(PhraseText.MonthName).ToList());

    private static string InYear(CronSchedule schedule) => schedule.Year is { } year ? $" in {year:0000}" : "";

    private static string DateRange(CronSchedule schedule, DaysOfMonth dates) => Runs(Dates(schedule, dates), PhraseText.Ordinal);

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

    private static string NamedDay(CronSchedule schedule) => schedule.Day switch
    {
        DaysOfMonth days => $"the {DateRange(schedule, days)}",
        DaysAndLastDay days => $"the {Runs(days.Days, PhraseText.Ordinal)} and the last day",
        LastDay { DaysBefore: 0 } => "the last day",
        LastDay last => $"the {PhraseText.Ordinal(last.DaysBefore + 1)} to last day",
        LastWeekday => "the last day from Monday to Friday",
        LastDayOfWeek last => $"the last {last.Day}",
        NearestWeekday { Day: 1 } => "the first day from Monday to Friday",
        NearestWeekday nearest => $"the day from Monday to Friday nearest the {PhraseText.Ordinal(nearest.Day)}",
        NthWeekday nth => $"the {PhraseText.Ordinal(nth.Nth)} {nth.Day}",
        WeekdaysInWeeks weeks => $"the {PhraseText.JoinWithAnd(weeks.Weeks.Select(PhraseText.Ordinal).ToList())} {Names(weeks.Days)}",
        _ => throw new InvalidOperationException($"Unknown day rule: {schedule.Day.GetType().Name}")
    };

    private static string OnlyWhereItOccurs(CronSchedule schedule) =>
        LacksDays(schedule) && (schedule.Day is not DaysOfMonth dates || Dates(schedule, dates).Count == 1) ? " that has one" : "";

    private static string Times(CronSchedule schedule, bool canPassMidnight = true)
    {
        var hours = canPassMidnight ? Hours(schedule) : schedule.Hours.Values(0, 23);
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
                _ when allDay => isOnTheHour ? "every hour"
                    : seconds[0] == 0 ? $"at minute {minutes[0]} of every hour"
                    : $"at minute {minutes[0]} and second {seconds[0]} of every hour",
                { } distance when hours.Count > 1 && isOnTheHour && hours[0] == 0 && hours.Count * distance == 24 => $"every {distance} hours",
                1 when hours.Count > LongestTimeList => $"every hour {fromTo}",
                { } distance when hours.Count > LongestTimeList => $"every {distance} hours {fromTo}",
                null when hours.Count > LongestTimeList && InARow(hours) is var rows && rows.All(row => row.Count > 1) =>
                    $"every hour {PhraseText.JoinWithAnd(rows.Select(row => FromTo(row, minutes, seconds)).ToList())}",
                _ => $"at {PhraseText.JoinWithAnd(hours.Select(hour => PhraseText.Time(new TimeOnly(hour, minutes[0], seconds[0]))).ToList())}"
            };
        }

        var runsInSeconds = seconds is not [0];
        var evenly = runsInSeconds ? Evenly(seconds, "second") : Evenly(minutes, "minute");
        var named = (runsInSeconds, evenly) switch
        {
            (true, null) when minutes.Count == 60 => $"at {NameSeconds(seconds)} of every minute",
            (true, null) => $"at {NameSeconds(seconds)} of {NameMinutes(minutes)}",
            (true, _) when minutes.Count < 60 => $"{evenly} in {NameMinutes(minutes)}",
            (false, null) => $"at {NameMinutes(minutes)}",
            _ => null
        };
        var namesMinutes = named is not null && minutes.Count < 60;
        var text = named ?? evenly!;
        if (allDay)
        {
            return namesMinutes ? $"{text} of every hour" : text;
        }

        var spans = InARow(hours).Select(row => FromTo(row, minutes, seconds));
        return $"{text}{(namesMinutes ? " of every hour" : "")} {PhraseText.JoinWithAnd(spans.ToList())}";
    }

    private static string FromTo(IReadOnlyList<int> hours, IReadOnlyList<int> minutes, IReadOnlyList<int> seconds) =>
        $"from {PhraseText.Time(new TimeOnly(hours[0], minutes[0], seconds[0]))} to {PhraseText.Time(new TimeOnly(hours[^1], minutes[^1], seconds[^1]))}";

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

    private static string NameSeconds(IReadOnlyList<int> seconds) =>
        $"{(seconds.Count == 1 ? "second" : "seconds")} {Runs(seconds, Number)}";

    private static string Number(int number) => $"{number}";

    /// <summary>
    /// "1st, 3rd and 10th to 15th"
    /// </summary>
    private static string Runs(IReadOnlyList<int> values, Func<int, string> name) =>
        PhraseText.JoinWithAnd(CronFormatHelpers.CompactList(values).Split(',')
            .Select(part => string.Join(" to ", part.Split('-').Select(value => name(int.Parse(value))))).ToList());

    private static string Names(IReadOnlyList<DayOfWeek> days) => PhraseText.JoinWithAnd(days.Select(day => $"{day}").ToList());
}
