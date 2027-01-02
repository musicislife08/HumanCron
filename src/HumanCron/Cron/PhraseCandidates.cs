using HumanCron.Cron.Days;
using HumanCron.Models.Internal;
using NodaTime;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Phrases that could say a schedule, the best wording first. They follow the written form: a list stays a list. Some say something else or
/// are no valid phrases, so each has to be checked.
/// </summary>
internal static class PhraseCandidates
{
    /// <summary>Steps with more values than this are worded as a range instead of a list</summary>
    private const int LongestStepList = 5;

    private const int MinutesPerHour = 60;
    private const int HoursPerDay = 24;
    private const int MonthsPerYear = 12;
    private const int LongestMonth = 31;

    /// <param name="schedule">What the phrase must say</param>
    public static IEnumerable<ScheduleSpec> Of(CronSchedule schedule)
    {
        var start = new ScheduleSpec { Interval = 1, Unit = IntervalUnit.Days, TimeZone = DateTimeZone.Utc, Year = schedule.Year };
        return from time in WithShortInterval(start, schedule).Concat(WithTimes(start, schedule)).SelectMany(spec => OrWithLists(spec, schedule))
            from day in WithDays(time, schedule)
            from month in WithMonths(day, schedule)
            select WithoutMidnight(month);
    }

    /// <summary>
    /// The same for a schedule that runs only in some of its days, weeks, months or years
    /// </summary>
    /// <param name="schedule">The days and times, as if it ran in each of them</param>
    /// <param name="interval">2 for every second week</param>
    /// <param name="unit">Days, weeks, months or years</param>
    /// <param name="namesDay">Whether the phrase names the day</param>
    /// <param name="namesTime">Whether the phrase names the time</param>
    public static IEnumerable<ScheduleSpec> Counting(CronSchedule schedule, int interval, IntervalUnit unit, bool namesDay, bool namesTime)
    {
        var start = new ScheduleSpec { Interval = 1, Unit = IntervalUnit.Days, TimeZone = DateTimeZone.Utc, Year = schedule.Year };
        return from time in namesTime ? WithTimes(start, schedule).SelectMany(spec => OrWithLists(spec, schedule)) : [start]
            from day in namesDay ? WithDays(time, schedule) : [time]
            where day.DayStep is null
            from month in ChooseMonths(day, schedule)
            select month with { Interval = interval, Unit = unit };
    }

    /// <summary>
    /// "every 2 days between the 1st and 31st of each month" already sounds like midnight, as "every 2 days" does
    /// </summary>
    private static ScheduleSpec WithoutMidnight(ScheduleSpec spec) =>
        spec.DayStep is not null && spec.TimeOfDay == TimeOnly.MinValue ? spec with { TimeOfDay = null } : spec;

    /// <summary>
    /// "every 15 minutes", "every 2 hours between 9am and 5pm of each day"
    /// </summary>
    private static IEnumerable<ScheduleSpec> WithShortInterval(ScheduleSpec start, CronSchedule schedule)
    {
        var minutes = schedule.Minutes.Values(0, MinutesPerHour - 1);
        var hours = schedule.Hours.Values(0, HoursPerDay - 1);
        if (schedule.Seconds.Values(0, MinutesPerHour - 1) is not [0] and var listed)
        {
            // Phrases have no words for a list of seconds, so "0,30" is every 30 seconds too
            var seconds = MinutesPerHour / listed.Count;
            if (listed.SequenceEqual(new Step(0, null, seconds).Values(0, MinutesPerHour - 1)) && MinutesPerHour % seconds == 0)
            {
                yield return WithHours(WithMinutes(start with { Interval = seconds, Unit = IntervalUnit.Seconds }, schedule.Minutes), schedule.Hours);
            }
        }
        else if (EvenInterval(schedule.Minutes, MinutesPerHour) is { } even)
        {
            yield return WithHours(start with { Interval = even, Unit = IntervalUnit.Minutes }, schedule.Hours);
        }
        else if (RangeStep(schedule.Minutes, minutes, MinutesPerHour - 1) is { } minuteStep)
        {
            yield return WithHours(
                start with
                {
                    Interval = minuteStep.Interval, Unit = IntervalUnit.Minutes,
                    MinuteStart = minuteStep.Start, MinuteEnd = minuteStep.End, MinuteStep = minuteStep.Interval
                },
                schedule.Hours);
        }
        else if (RangeStep(schedule.Hours, hours, HoursPerDay - 1) is { } hourStep)
        {
            yield return WithMinutes(
                start with
                {
                    Interval = hourStep.Interval, Unit = IntervalUnit.Hours, HourStart = hourStep.Start, HourEnd = hourStep.End, HourStep = hourStep.Interval
                },
                schedule.Minutes);
        }
        else if (EvenInterval(schedule.Hours, HoursPerDay) is { } interval)
        {
            yield return WithMinutes(start with { Interval = interval, Unit = IntervalUnit.Hours }, schedule.Minutes);
        }
    }

    /// <summary>
    /// "at 9am", "at hours 9,17 at minutes 0,30"
    /// </summary>
    private static IEnumerable<ScheduleSpec> WithTimes(ScheduleSpec start, CronSchedule schedule)
    {
        if (schedule.Seconds.Values(0, MinutesPerHour - 1) is not [0])
        {
            yield break;
        }

        if (schedule.Hours.Values(0, HoursPerDay - 1) is [var hour] && schedule.Minutes.Values(0, MinutesPerHour - 1) is [var minute])
        {
            yield return start with { TimeOfDay = new TimeOnly(hour, minute) };
            yield break;
        }

        var spec = WithMinutes(WithHours(start, schedule.Hours), schedule.Minutes);
        spec = spec is { HourList: null, HourStart: null } ? spec with { HourList = schedule.Hours.Values(0, HoursPerDay - 1) } : spec;
        var minutes = schedule.Minutes.Values(0, MinutesPerHour - 1);
        yield return minutes.Count == MinutesPerHour ? spec with { MinuteStart = null, MinuteEnd = null, MinuteList = minutes } : spec;
    }

    /// <summary>
    /// A window that continues in the next day or hour is not true for every schedule. Then its hours or minutes are listed.
    /// </summary>
    private static IEnumerable<ScheduleSpec> OrWithLists(ScheduleSpec spec, CronSchedule schedule)
    {
        yield return spec;
        if (spec.HourStart > spec.HourEnd || spec.MinuteStart > spec.MinuteEnd)
        {
            yield return spec with
            {
                HourStart = null, HourEnd = null, HourList = spec.HourStart is null ? spec.HourList : schedule.Hours.Values(0, HoursPerDay - 1),
                MinuteStart = null, MinuteEnd = null, MinuteList = spec.MinuteStart is null ? spec.MinuteList : schedule.Minutes.Values(0, MinutesPerHour - 1)
            };
        }
    }

    private static ScheduleSpec WithHours(ScheduleSpec spec, CronField field)
    {
        var hours = field.Values(0, HoursPerDay - 1);
        if (hours.Count == HoursPerDay && (spec.Unit < IntervalUnit.Days || field is AnyValue))
        {
            return spec;
        }

        return Range(field, 0, HoursPerDay - 1) is var (start, end) ? spec with { HourStart = start, HourEnd = end } : spec with { HourList = hours };
    }

    /// <summary>
    /// Nothing when the schedule runs on the hour, or in every minute
    /// </summary>
    private static ScheduleSpec WithMinutes(ScheduleSpec spec, CronField field)
    {
        var minutes = field.Values(0, MinutesPerHour - 1);
        if (minutes.Count == MinutesPerHour || (minutes is [0] && spec.Unit != IntervalUnit.Seconds))
        {
            return spec;
        }

        return Range(field, 0, MinutesPerHour - 1) is var (start, end) ? spec with { MinuteStart = start, MinuteEnd = end } : spec with { MinuteList = minutes };
    }

    private static IEnumerable<ScheduleSpec> WithDays(ScheduleSpec spec, CronSchedule schedule)
    {
        var isShort = spec.Unit < IntervalUnit.Days;
        var monthly = spec with { Unit = IntervalUnit.Months };
        return schedule.Day switch
        {
            EveryDay => [spec],
            _ when isShort && schedule.SampleDates().Count() == (schedule with { Day = new EveryDay() }).SampleDates().Count() => [spec],
            DaysOfWeek weekdays => [WithWeekdays(isShort ? spec : spec with { Unit = IntervalUnit.Weeks }, weekdays)],
            DaysOfMonth dates => WithDates(spec, dates, schedule),
            WeekdaysOnDates { Weekdays: [var weekday] } when !isShort =>
            [
                .. Enumerable.Range(1, 5).Select(nth => monthly with { DayOfWeek = weekday, NthOccurrence = nth }),
                monthly with { DayOfWeek = weekday, IsLastDayOfWeek = true }
            ],
            _ when isShort => [],
            LastDay { DaysBefore: 0 } => [monthly with { IsLastDay = true }],
            LastDay last => [monthly with { LastDayOffset = last.DaysBefore }],
            LastWeekday => [monthly with { IsLastDay = true, IsNearestWeekday = true }],
            NearestWeekday nearest => [monthly with { DayOfMonth = nearest.Day, IsNearestWeekday = true }],
            NthWeekday nth => [monthly with { DayOfWeek = nth.Day, NthOccurrence = nth.Nth }],
            LastDayOfWeek last => [monthly with { DayOfWeek = last.Day, IsLastDayOfWeek = true }],
            _ => []
        };
    }

    private static ScheduleSpec WithWeekdays(ScheduleSpec spec, DaysOfWeek weekdays) => weekdays.Days switch
    {
        [var single] => spec with { DayOfWeek = single },
        [DayOfWeek.Sunday, DayOfWeek.Saturday] => spec with { DayPattern = DayPattern.Weekends },
        [DayOfWeek.Monday, .., DayOfWeek.Friday] and { Count: 5 } => spec with { DayPattern = DayPattern.Weekdays },
        { Count: > 2 } days when days.Count(day => !days.Contains(Before(day))) <= 1 && days.FirstOrDefault(day => !days.Contains(Before(day))) is var first =>
            spec with { DayOfWeekStart = first, DayOfWeekEnd = (DayOfWeek)(((int)first + days.Count - 1) % 7) },
        var days => spec with { DayOfWeekList = days }
    };

    private static DayOfWeek Before(DayOfWeek day) => (DayOfWeek)(((int)day + 6) % 7);

    private static IEnumerable<ScheduleSpec> WithDates(ScheduleSpec spec, DaysOfMonth dates, CronSchedule schedule)
    {
        var isShort = spec.Unit < IntervalUnit.Days;
        var monthly = isShort ? spec : spec with { Unit = IntervalUnit.Months };
        var written = dates.Days.Values(1, LongestMonth);
        if (written.Count > 1 && Range(dates.Days, 1, LongestMonth) is var (start, end))
        {
            // Not "every 3 months between the 1st and 15th", which sounds like one run every 3 months
            yield return spec with { DayStart = start, DayEnd = end };
        }

        if (!isShort && RangeStep(dates.Days, written, LongestMonth) is { } step)
        {
            yield return spec with { Interval = step.Interval, DayStart = step.Start, DayEnd = step.End, DayStep = step.Interval };
        }

        // A phrase cannot name February 30
        var occurring = schedule.SampleDates().Select(date => date.Day).Distinct().Order().ToList();
        if (occurring is [var day])
        {
            yield return schedule.Months.Values(1, MonthsPerYear).Count == 1
                ? monthly with { DayOfMonth = day, Unit = isShort ? spec.Unit : IntervalUnit.Years }
                : monthly with { DayOfMonth = day };
        }

        if (!isShort && occurring.Count > 1)
        {
            yield return monthly with { DayList = occurring, DayOfMonth = occurring[0] };
        }

        if (isShort && occurring.Count > 1 && InARow(occurring) is var (first, last))
        {
            yield return spec with { DayStart = first, DayEnd = last };
        }
    }

    /// <summary>
    /// The range that these dates form, also around the end of the month: 1 to 5 and 25 to 31. Null when they form none.
    /// </summary>
    private static ValueRange? InARow(IReadOnlyList<int> dates)
    {
        var gaps = dates.Zip(dates.Skip(1)).Where(pair => pair.Second != pair.First + 1).ToList();
        return gaps switch
        {
            _ when dates.Count == 0 => null,
            [] => new ValueRange(dates[0], dates[^1]),
            [var gap] when dates[0] == 1 && dates[^1] == LongestMonth => new ValueRange(gap.Second, gap.First),
            _ => null
        };
    }

    /// <summary>
    /// "every 3 months" when the interval is still free, and the names of the months
    /// </summary>
    private static IEnumerable<ScheduleSpec> WithMonths(ScheduleSpec spec, CronSchedule schedule) =>
        spec is { Unit: IntervalUnit.Months, Interval: 1 } && EvenInterval(schedule.Months, MonthsPerYear, 1) is > 1 and { } interval
            ? ChooseMonths(spec, schedule).Prepend(spec with { Interval = interval })
            : ChooseMonths(spec, schedule);

    private static IEnumerable<ScheduleSpec> ChooseMonths(ScheduleSpec spec, CronSchedule schedule)
    {
        var months = schedule.Months.Values(1, MonthsPerYear);
        return
        [
            spec with
            {
                Month = months.Count == MonthsPerYear ? new MonthSpecifier.None()
                    : months is [var single] ? new MonthSpecifier.Single(single)
                    : Range(schedule.Months, 1, MonthsPerYear) is var (start, end) && start < end ? new MonthSpecifier.Range(start, end)
                    : new MonthSpecifier.List(months)
            }
        ];
    }

    /// <summary>
    /// 15 for "*/15" and 1 for "*", or null when cron does not keep the distance into the next hour, day or year
    /// </summary>
    private static int? EvenInterval(CronField field, int count, int first = 0) => field switch
    {
        AnyValue => 1,
        Step { Interval: 1 } step when step.Start == first && step.Values(first, first + count - 1).Count == count && count == MinutesPerHour => 1,
        Step { End: null } step when step.Start == first && step.Interval < count && count % step.Interval == 0 => step.Interval,
        _ => null
    };

    /// <summary>
    /// A step that is worded as a range: one that is written with a range, or one with many values
    /// </summary>
    private static Step? RangeStep(CronField field, IReadOnlyList<int> values, int last) => field switch
    {
        Step { Interval: > 1, End: not null } step => step,
        Step { Interval: > 1 } step when values.Count > LongestStepList && !(step.Start == 0 && (last + 1) % step.Interval == 0) => step with { End = last },
        _ => null
    };

    /// <summary>
    /// The first and last value of a range, which can continue past the end of the field: 22 and 6
    /// </summary>
    private static ValueRange? Range(CronField field, int min, int max) => field switch
    {
        Step { Interval: 1, End: { } end } step => new ValueRange(step.Start, end),
        ValueList { Listed: { Count: > 2 } listed } when listed[0] > listed[^1] &&
                                                         listed.Zip(listed.Skip(1)).All(pair => pair.Second == (pair.First == max ? min : pair.First + 1)) =>
            new ValueRange(listed[0], listed[^1]),
        _ => null
    };
}
