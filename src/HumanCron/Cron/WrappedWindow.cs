using HumanCron.Cron.Days;
using HumanCron.Cron.Relaxed;
using HumanCron.Models.Internal;
using HumanCron.Utilities;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Windows that continue in the next day, month or hour: between 10pm and 6am. Cron runs all hours of a window on the same date, so "every monday
/// between 10pm and 6am" runs early on Monday and not early on Tuesday. That is what the phrase says only when the next day is chosen too. The same is true
/// for dates and the next month, and for minutes and the next hour.
/// </summary>
internal static class WrappedWindow
{
    /// <param name="spec">The phrase</param>
    /// <param name="schedule">When it would run, or how it would run in each week or month if the interval skips some</param>
    /// <param name="scheduler">The name of the target at the start of a sentence</param>
    public static CompileRefusal? Find(ScheduleSpec spec, CronSchedule schedule, string scheduler)
    {
        var asked = spec;
        if (CompileRules.FirstRunAfterClosingHour(spec, schedule) is not null)
        {
            // The last hour is left out, and after that the window can end before midnight
            spec = CompileRules.WithoutLastHour(spec);
            schedule = schedule with { Hours = CronScheduleBuilder.Build(spec).Hours };
        }

        if (DescribeProblem(spec, schedule, scheduler) is null || DescribeProblem(asked, schedule, scheduler) is not { } problem)
        {
            return null;
        }

        var runs = CompileRules.IsEven(spec)
            ? ScheduleDescription.Describe(schedule, namesMidnight: true)
            : ScheduleDescription.DescribeEvery(InCountedOrder(schedule, spec.Unit), spec.Interval, spec.Unit, namesDay: schedule.Day is not EveryDay, namesMidnight: true);
        return new CompileRefusal($"{problem} It would run {runs}.", "If that is fine, use", ListValues(spec, schedule) is { } listed ? [listed] : []);
    }

    /// <summary>
    /// "Saturday and Sunday" for a counted weekend, which is one weekend and not the two ends of a week
    /// </summary>
    private static CronSchedule InCountedOrder(CronSchedule schedule, IntervalUnit unit) =>
        unit == IntervalUnit.Weeks && schedule.Day is DaysOfWeek weekdays ? schedule with { Day = weekdays.InOrderFrom(weekdays.StartOfWeekendRow()) } : schedule;

    /// <summary>
    /// Why the window does not mean what the phrase says, or null when it does
    /// </summary>
    public static string? DescribeProblem(ScheduleSpec spec, CronSchedule schedule, string scheduler)
    {
        string?[] problems =
        [
            SplitsHours(spec, schedule)
                ? $"The time between {PhraseText.Hour(spec.HourStart!.Value)} and {PhraseText.Hour(spec.HourEnd!.Value)} goes past midnight, " +
                  $"but {scheduler} only runs on the days that the phrase chooses."
                : null,
            SplitsDates(spec, schedule)
                ? $"The days between the {PhraseText.Ordinal(spec.DayStart!.Value)} and {PhraseText.Ordinal(spec.DayEnd!.Value)} go past the end of the month, " +
                  $"but {scheduler} only runs in the months that the phrase chooses."
                : null,
            SplitsMinutes(spec, schedule)
                ? $"The minutes between {spec.MinuteStart} and {spec.MinuteEnd} go past the end of the hour, but {scheduler} only runs in the hours that the phrase chooses."
                : null
        ];

        return problems.All(problem => problem is null) ? null : string.Join(' ', problems.OfType<string>());
    }

    private static bool SplitsHours(ScheduleSpec spec, CronSchedule schedule) =>
        spec is { HourStart: { } start, HourEnd: { } end } && start > end && schedule.Hours.Values(0, 23)[0] <= end &&
        (SkipsPeriods(spec) || !schedule.RunsEveryDay);

    private static bool SplitsDates(ScheduleSpec spec, CronSchedule schedule) =>
        spec is { DayStart: { } start, DayEnd: { } end } && start > end &&
        (SkipsPeriods(spec) || schedule.Year is not null || schedule.Months.Values(1, 12).Count < 12) && schedule.SampleDates().Any(date => date.Day <= end);

    /// <summary>
    /// The last window of a day continues in the next one, so that every hour of Monday is not enough
    /// </summary>
    private static bool SplitsMinutes(ScheduleSpec spec, CronSchedule schedule) =>
        spec is { MinuteStart: { } start, MinuteEnd: { } end } && start > end && schedule.Minutes.Values(0, 59)[0] <= end &&
        (SkipsPeriods(spec) || schedule.Hours.Values(0, 23).Count < 24 || !schedule.RunsEveryDay);

    /// <summary>
    /// "every 2 weeks". A step through a range of days skips none of its own.
    /// </summary>
    private static bool SkipsPeriods(ScheduleSpec spec) => spec is { Unit: >= IntervalUnit.Days, Interval: > 1, DayStep: null };

    /// <summary>
    /// The same runs with a list instead of the window, which does not sound as if it continued. Null when no phrase can have such a list.
    /// </summary>
    private static ScheduleSpec? ListValues(ScheduleSpec spec, CronSchedule schedule)
    {
        if (SplitsDates(spec, schedule))
        {
            if (spec.Unit < IntervalUnit.Days)
            {
                return null;
            }

            IReadOnlyList<int> dates = schedule.SampleDates().Select(date => date.Day).Distinct().Order().ToList();
            spec = spec with
            {
                DayStart = null, DayEnd = null, DayStep = null, DayList = dates, DayOfMonth = dates[0],
                Interval = spec.Unit == IntervalUnit.Days ? 1 : spec.Interval, Unit = spec.Unit == IntervalUnit.Days ? IntervalUnit.Months : spec.Unit
            };
        }

        if (SplitsMinutes(spec, schedule))
        {
            spec = spec with { MinuteStart = null, MinuteEnd = null, MinuteStep = null, MinuteList = schedule.Minutes.Values(0, 59) };
            spec = spec is { Unit: IntervalUnit.Minutes, Interval: > 1 } ? spec with { Interval = 1, Unit = IntervalUnit.Hours } : spec;
        }

        if (SplitsHours(spec, schedule))
        {
            spec = spec with { HourStart = null, HourEnd = null, HourStep = null, EndsOnTheHour = false, HourList = schedule.Hours.Values(0, 23) };
            spec = spec is { Unit: IntervalUnit.Hours, Interval: > 1 } ? spec with { Interval = 1, Unit = IntervalUnit.Days } : spec;
        }

        return spec;
    }
}
