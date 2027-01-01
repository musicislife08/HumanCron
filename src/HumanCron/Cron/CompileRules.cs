using HumanCron.Cron.Days;
using HumanCron.Models.Internal;
using HumanCron.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Finds the reason why cron cannot run a schedule exactly as it is written
/// </summary>
internal static class CompileRules
{
    /// <summary>
    /// The first problem, or null when <see cref="CronScheduleBuilder"/> can build the schedule
    /// </summary>
    public static CompileRefusal? FindProblem(ScheduleSpec spec, SuggestionTarget target) =>
        FindContradiction(spec, target)
        ?? (IsEven(spec) ? null : IntervalAdvice.Refuse(spec, target.Name))
        ?? FindProblemInResult(spec, CronScheduleBuilder.Build(spec), target);

    /// <summary>
    /// The same for relaxed mode, which runs a window that goes past midnight on single dates and says so
    /// </summary>
    public static bool RunsByDate(ScheduleSpec spec) =>
        FindContradiction(spec, SuggestionTarget.Any) is null && IsEven(spec) && CronScheduleBuilder.Build(spec) is var schedule &&
        (FindDateThatNeverOccurs(spec, schedule) ?? FindRunAfterClosingHour(spec, schedule, SuggestionTarget.Any)) is null;

    /// <summary>
    /// The first problem that has nothing to do with how even the interval is, so that no scheduler can run it
    /// </summary>
    public static CompileRefusal? FindContradiction(ScheduleSpec spec, SuggestionTarget target) =>
        FindUnusablePart(spec)
        ?? FindDayAndWeekday(spec, target)
        ?? FindMissingDay(spec, target)
        ?? FindUnusedTime(spec)
        ?? FindMonthsChosenTwice(spec);

    /// <summary>
    /// A message about a part of a refused phrase that the target lacks, which is then the better reason
    /// </summary>
    public static string? FindUnsupportedPart(ScheduleSpec spec, SuggestionTarget target) =>
        target.Dialect is { } dialect && FindUnusablePart(spec) is null
            ? CronRenderer.FindUnsupportedPart(CronScheduleBuilder.Build(spec), dialect)
            : null;

    /// <summary>
    /// Parts that are incomplete or given twice. The parser never produces these, but a part must not be
    /// dropped silently when other code does.
    /// </summary>
    private static CompileRefusal? FindUnusablePart(ScheduleSpec spec)
    {
        if (spec.Interval < 1)
        {
            return CompileRefusal.WithoutSuggestion($"The interval must be 1 or more, got: {spec.Interval}.");
        }

        if (spec.Year < 1)
        {
            return CompileRefusal.WithoutSuggestion($"There is no year {spec.Year:0000}, so this would never run.");
        }

        if (IsIncomplete(spec.SecondStart, spec.SecondEnd, spec.SecondStep) ||
            IsIncomplete(spec.MinuteStart, spec.MinuteEnd, spec.MinuteStep) ||
            IsIncomplete(spec.HourStart, spec.HourEnd, spec.HourStep) ||
            IsIncomplete(spec.DayStart, spec.DayEnd, spec.DayStep) ||
            spec.DayOfWeekStart.HasValue != spec.DayOfWeekEnd.HasValue ||
            (spec.EndsOnTheHour && spec.HourEnd is null))
        {
            return CompileRefusal.WithoutSuggestion("A range needs a first and a last value, and a step of 1 or more.");
        }

        if ((spec.IsNearestWeekday && spec is { IsLastDay: false, DayOfMonth: null }) ||
            (spec.DayOfWeek is null && (spec.IsLastDayOfWeek || spec.NthOccurrence.HasValue)))
        {
            return CompileRefusal.WithoutSuggestion("The day is incomplete. Say which day it is.");
        }

        var ofMonth = DayRuleReader.OfMonth(spec).Count;
        var givenTwice = ofMonth > 1 ? "day of the month"
            : DayRuleReader.OfWeek(spec).Count > 1 ? "day of the week"
            : Count(spec.SecondList, spec.SecondStart) + (spec.Second.HasValue ? 1 : 0) > 1 ? "seconds"
            : Count(spec.MinuteList, spec.MinuteStart) > 1 ? "minutes"
            : Count(spec.HourList, spec.HourStart) > 1 ? "hours"
            : null;
        if (givenTwice is not null)
        {
            return CompileRefusal.WithoutSuggestion($"The {givenTwice} can be given only once.");
        }

        return LosesInterval(spec)
            ? CompileRefusal.WithoutSuggestion(
                $"\"{PhraseWriter.Interval(spec)}\" cannot be combined with a choice of {spec.Unit.ToString().ToLowerInvariant()}.")
            : null;
    }

    private static bool IsIncomplete(int? start, int? end, int? step) =>
        start.HasValue != end.HasValue || (step.HasValue && start is null) || step < 1;

    private static int Count(IReadOnlyList<int>? list, int? start) =>
        (list is { Count: > 0 } ? 1 : 0) + (start.HasValue ? 1 : 0);

    /// <summary>
    /// "every 2 hours" needs either all hours, or a range that it steps through
    /// </summary>
    private static bool LosesInterval(ScheduleSpec spec) => spec.Interval > 1 && spec.Unit switch
    {
        IntervalUnit.Seconds => spec.SecondList is { Count: > 0 } || spec.Second.HasValue ||
                                (spec.SecondStart.HasValue && spec.SecondStep != spec.Interval),
        IntervalUnit.Minutes => spec.MinuteList is { Count: > 0 } ||
                                (spec.MinuteStart.HasValue && (spec.MinuteStep != spec.Interval || spec.Interval > 59)),
        IntervalUnit.Hours => spec.HourList is { Count: > 0 } ||
                              (spec.HourStart.HasValue && (spec.HourStep != spec.Interval || spec.Interval > 23)),
        IntervalUnit.Days => spec.DayStart.HasValue && spec.DayStep != spec.Interval,
        _ => false
    };

    /// <summary>
    /// Some schedulers run when both match, others when either does
    /// </summary>
    private static CompileRefusal? FindDayAndWeekday(ScheduleSpec spec, SuggestionTarget target)
    {
        if (PhraseWriter.Day(spec) is not { } day)
        {
            return null;
        }

        if (PhraseWriter.Weekdays(spec) is { } weekdays)
        {
            var problem = $"\"{day}\" and \"{weekdays}\" both say which day to run, and schedulers disagree about what that means.";

            return target.HasNthWeekday && FindWeekOfMonth(spec) is { } nth
                ? new CompileRefusal(problem, "Use", [nth])
                : new CompileRefusal(problem, "Use only one of them, for example", [WithoutWeekdays(Daily(spec)), WithoutDay(spec)]);
        }

        return spec.Unit == IntervalUnit.Weeks
            ? CompileRefusal.WithoutSuggestion($"\"{PhraseWriter.Interval(spec)}\" and \"{day}\" both say which day to run.")
            : null;
    }

    /// <summary>
    /// A weekly schedule without its weekday runs on each of the chosen days
    /// </summary>
    private static ScheduleSpec Daily(ScheduleSpec spec) =>
        spec is { Unit: IntervalUnit.Weeks, Interval: 1 } ? spec with { Unit = IntervalUnit.Days } : spec;

    /// <summary>
    /// "every monday between the 8th and 14th" is the 2nd Monday
    /// </summary>
    private static ScheduleSpec? FindWeekOfMonth(ScheduleSpec spec) =>
        spec is { Interval: 1, Unit: IntervalUnit.Days or IntervalUnit.Weeks, DayStep: null, DayStart: { } start, DayEnd: { } end } &&
        start % 7 == 1 && start <= 22 && end == start + 6 &&
        DayRuleReader.OfWeek(spec) is [{ Days: [var weekday] }]
            ? WithoutDay(WithoutWeekdays(spec)) with { Unit = IntervalUnit.Months, DayOfWeek = weekday, NthOccurrence = start / 7 + 1 }
            : null;

    /// <summary>
    /// "every month on monday", "every month in january" and "every year on last day" leave open which day
    /// </summary>
    private static CompileRefusal? FindMissingDay(ScheduleSpec spec, SuggestionTarget target)
    {
        if (spec.Unit is not (IntervalUnit.Months or IntervalUnit.Years))
        {
            return null;
        }

        var interval = PhraseWriter.Interval(spec);
        if (PhraseWriter.Weekdays(spec) is { } weekdays)
        {
            var single = DayRuleReader.OfWeek(spec) is [{ Days: [var weekday] }]
                ? WithoutWeekdays(spec) with { DayOfWeek = weekday }
                : null;

            return new CompileRefusal(
                $"\"{interval}\" and \"on {weekdays}\" do not say which {weekdays} to run on" +
                (target.HasNthWeekday ? "." : $", and {target.Name} cannot pick one."),
                "Use for example",
                single is null ? [] : [single with { NthOccurrence = 1 }, single with { IsLastDayOfWeek = true }]);
        }

        if (spec.Unit == IntervalUnit.Months && PhraseWriter.Day(spec) is null && PhraseWriter.Months(spec) is { } months)
        {
            return new CompileRefusal(
                $"\"{interval}\" and \"{months}\" do not say which day to run.",
                "Use for example",
                [spec with { Interval = 1, DayOfMonth = 1 }, spec with { Interval = 1, Unit = IntervalUnit.Days }]);
        }

        // Cron fills in January, but the last day of the year is in December.
        return NeedsMonth(spec)
            ? new CompileRefusal(
                $"\"{interval}\" and \"{PhraseWriter.Day(spec)}\" do not say which month to run in.",
                "Use for example",
                [spec with { Month = new MonthSpecifier.Single(12) }, spec with { Month = new MonthSpecifier.Single(1) }])
            : null;
    }

    /// <summary>
    /// "every year on last day" does not say which month
    /// </summary>
    public static bool NeedsMonth(ScheduleSpec spec) =>
        IsYearly(spec) && spec.Month is MonthSpecifier.None &&
        DayRuleReader.OfMonth(spec) is [LastDay or LastWeekday or LastDayOfWeek];

    /// <summary>
    /// 12 months are a year
    /// </summary>
    private static bool IsYearly(ScheduleSpec spec) =>
        spec.Unit == IntervalUnit.Years || (spec.Unit == IntervalUnit.Months && spec.Interval % 12 == 0);

    /// <summary>
    /// A time sets the hour of a day, or where an interval starts counting. Next to chosen hours or minutes
    /// it can do neither.
    /// </summary>
    private static CompileRefusal? FindUnusedTime(ScheduleSpec spec)
    {
        if (spec.TimeOfDay is not { } time || PhraseWriter.Time(spec) is not { } text)
        {
            return null;
        }

        var hasSeconds = spec.Second.HasValue || Count(spec.SecondList, spec.SecondStart) > 0;
        var hasMinutes = Count(spec.MinuteList, spec.MinuteStart) > 0;
        if (Count(spec.HourList, spec.HourStart) > 0 || (hasMinutes && time.Minute != 0) || (hasSeconds && time.Second != 0))
        {
            return CompileRefusal.WithoutSuggestion($"\"{text}\" cannot be combined with other hours, minutes or seconds.");
        }

        return LeavesHourOpen(spec)
            ? new CompileRefusal(
                $"\"{PhraseWriter.Interval(spec)}\" and \"{text}\" do not say whether to run only in that hour.",
                "To run only then, use", [spec with { TimeOfDay = null, HourList = [time.Hour] }])
            : null;
    }

    /// <summary>
    /// "every hour at 9am at minutes 0,30" does not say whether to run only in that hour
    /// </summary>
    public static bool LeavesHourOpen(ScheduleSpec spec) =>
        spec.TimeOfDay is not null && Count(spec.MinuteList, spec.MinuteStart) > 0 &&
        spec is { Unit: IntervalUnit.Seconds or IntervalUnit.Minutes } or { Unit: IntervalUnit.Hours, Interval: 1 };

    /// <summary>
    /// "every 3 months on april 10": the interval and the month each choose the months
    /// </summary>
    public static bool ChoosesMonthsTwice(ScheduleSpec spec) =>
        spec is { Unit: IntervalUnit.Months, Interval: > 1 } && !IsYearly(spec) && PhraseWriter.Months(spec) is not null;

    private static CompileRefusal? FindMonthsChosenTwice(ScheduleSpec spec) =>
        ChoosesMonthsTwice(spec)
            ? new CompileRefusal(
                $"\"{PhraseWriter.Interval(spec)}\" and \"{PhraseWriter.Months(spec)}\" both say which months to run in.",
                "To run in those months only, use", [spec with { Interval = 1 }])
            : null;

    /// <summary>
    /// Cron restarts its count in every field, so an interval is exact only when it divides the field evenly.
    /// A step through a range says so itself.
    /// </summary>
    public static bool IsEven(ScheduleSpec spec) => spec.Unit switch
    {
        IntervalUnit.Seconds => spec.SecondStart.HasValue || 60 % spec.Interval == 0,
        IntervalUnit.Minutes => spec.MinuteStart.HasValue || 60 % spec.Interval == 0,
        IntervalUnit.Hours => spec.HourStart.HasValue || 24 % spec.Interval == 0,
        IntervalUnit.Days => spec.DayStart.HasValue || spec.Interval == 1,
        IntervalUnit.Months => 12 % spec.Interval == 0,
        _ => spec.Interval == 1
    };

    /// <summary>
    /// The first problem with the days and times themselves: dates that never occur, windows that cannot continue in the next day, month or hour, or
    /// runs after the closing hour
    /// </summary>
    public static CompileRefusal? FindProblemInResult(ScheduleSpec spec, CronSchedule schedule, SuggestionTarget target) =>
        FindDateThatNeverOccurs(spec, schedule) ?? WrappedWindow.Find(spec, schedule, target.Name) ?? FindRunAfterClosingHour(spec, schedule, target);

    private static CompileRefusal? FindDateThatNeverOccurs(ScheduleSpec spec, CronSchedule schedule)
    {
        var when = PhraseWriter.Months(spec) + (spec.Year is { } year ? $" in {year:0000}" : "");
        if (schedule.Day is DaysOfMonth { Days: ValueList list, IsWrappedRange: false })
        {
            var never = list.Listed.Where(day =>
                !(schedule with { Day = new DaysOfMonth(new ValueList([day])) }).SampleDates().Any()).ToList();
            if (never.Count > 0)
            {
                return CompileRefusal.WithoutSuggestion(
                    $"There is no {PhraseText.OrdinalList(never)} {when.Trim()}, so that would never run.");
            }
        }

        return schedule.SampleDates().Any()
            ? null
            : CompileRefusal.WithoutSuggestion($"\"{PhraseWriter.Day(spec)}\" does not occur {when.Trim()}, so this would never run.");
    }

    /// <summary>
    /// "every 30 minutes between 9am and 5pm" must not run at 5:30pm, but cron only knows whole hours
    /// </summary>
    private static CompileRefusal? FindRunAfterClosingHour(ScheduleSpec spec, CronSchedule schedule, SuggestionTarget target)
    {
        return FirstRunAfterClosingHour(spec, schedule) is { } time
            ? new CompileRefusal(
                $"{target.Name} would also run at {PhraseText.Time(time)}, because it can only stop at the end of an hour.",
                "To leave out the last hour, use",
                spec.HourStart == spec.HourEnd ? [] : [WithoutLastHour(spec)])
            {
                Note = $"This leaves out the last hour, because it would also run at {PhraseText.Time(time)}."
            }
            : null;
    }

    /// <summary>
    /// The first time in the last hour of a window at which cron would still run, or null when it stops in time
    /// </summary>
    public static TimeOnly? FirstRunAfterClosingHour(ScheduleSpec spec, CronSchedule schedule) =>
        spec is { EndsOnTheHour: true, HourEnd: { } end } && schedule.Hours.Values(0, 23).Contains(end)
            ? schedule.Minutes.Values(0, 59)
                .SelectMany(minute => schedule.Seconds.Values(0, 59).Select(second => new TimeOnly(end, minute, second)))
                .Where(time => time > new TimeOnly(end, 0))
                .Cast<TimeOnly?>()
                .FirstOrDefault()
            : null;

    /// <summary>
    /// The window one hour shorter, for a range of more than one hour
    /// </summary>
    public static ScheduleSpec WithoutLastHour(ScheduleSpec spec) => spec with { HourEnd = (spec.HourEnd + 23) % 24, EndsOnTheHour = false };

    /// <summary>
    /// The schedule without plain weekdays such as "on monday" or "on weekdays"
    /// </summary>
    public static ScheduleSpec WithoutWeekdays(ScheduleSpec spec) => spec with
    {
        DayOfWeek = null, DayPattern = null, DayOfWeekList = null, DayOfWeekStart = null, DayOfWeekEnd = null
    };

    private static ScheduleSpec WithoutDay(ScheduleSpec spec) => spec with
    {
        DayOfMonth = null, DayList = null, DayStart = null, DayEnd = null, DayStep = null,
        IsLastDay = false, LastDayOffset = null, IsNearestWeekday = false
    };
}
