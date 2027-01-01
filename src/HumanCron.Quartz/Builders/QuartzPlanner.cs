using HumanCron.Cron;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Utilities;
using HumanCron.Validation;
using NodaTime;
using Quartz;
using System;
using CronModelBuilder = HumanCron.Cron.CronScheduleBuilder;
using IntervalUnit = HumanCron.Models.Internal.IntervalUnit;
using QuartzCronScheduleBuilder = Quartz.CronScheduleBuilder;

namespace HumanCron.Quartz;

/// <summary>
/// Creates the three kinds of Quartz schedules, with their start, gap and skipped dates, and knows which years Quartz can run
/// </summary>
internal static class QuartzPlanner
{
    /// <param name="schedule">Days that Quartz has cron text for</param>
    /// <param name="zone">The zone it runs in</param>
    public static ParseResult<QuartzSchedulePlan>.Success PlanCron(CronSchedule schedule, DateTimeZone zone)
    {
        if (CronRenderer.Render(schedule, CronDialect.Quartz) is not ParseResult<string>.Success rendered)
        {
            throw new InvalidOperationException($"Quartz has no cron text for {schedule.Day.GetType().Name}.");
        }

        return Accept(
            QuartzCronScheduleBuilder.Create(rendered.Value).InTimeZone(TimeZoneConverter.ToTimeZoneInfo(zone)),
            null,
            () => TightestGapCalculator.Calculate(schedule),
            SkippedDateDetector.Detect(schedule, CronDialect.Quartz));
    }

    /// <param name="recurrence">Days that <see cref="QuartzRecurrenceBuilder"/> can write</param>
    /// <param name="firstRun">The first run in the user's zone</param>
    /// <param name="now">The current time in the user's zone</param>
    /// <param name="runsIn">The zone of the trigger</param>
    public static ParseResult<QuartzSchedulePlan>.Success PlanRecurrence(
        QuartzRecurrence recurrence, LocalDateTime firstRun, ZonedDateTime now, DateTimeZone runsIn) => Accept(
        QuartzRecurrenceBuilder.Build(recurrence, runsIn),
        recurrence.CountsFromStart ? recurrence.StartFor(firstRun, runsIn) : null,
        () => recurrence.ShortestGap(firstRun.Date),
        SkippedDateDetector.Detect(recurrence.Fitting, CronDialect.Quartz, recurrence.ReachedMonths(firstRun.Date, now.Date)));

    /// <param name="spec">An interval of seconds, minutes or hours that may name a time, and nothing else</param>
    /// <param name="now">The current time in the user's zone</param>
    /// <param name="runsIn">The zone of the trigger. It makes no difference for the runs, because they count real time.</param>
    public static ParseResult<QuartzSchedulePlan>.Success PlanInterval(ScheduleSpec spec, ZonedDateTime now, DateTimeZone runsIn)
    {
        var interval = IntervalUnits.InLargestUnit(spec);
        Instant? start = null;
        if (spec.TimeOfDay is not null)
        {
            var everyDayAtThatTime = CronModelBuilder.Build(
                new ScheduleSpec { Interval = 1, Unit = IntervalUnit.Days, TimeOfDay = spec.TimeOfDay, TimeZone = spec.TimeZone });
            start = FittingTimes.FindNext(everyDayAtThatTime, now, mustExist: true)?.InZoneLeniently(now.Zone).ToInstant();
        }

        return Accept(QuartzCalendarIntervalBuilder.Build(interval, runsIn), start, () => QuartzCalendarIntervalBuilder.Gap(interval), null);
    }

    /// <summary>
    /// Why Quartz cannot run anything in a year, without an end for the sentence. Null when it can.
    /// </summary>
    public static string? FindUnusableYear(int? year, ZonedDateTime now)
    {
        if (year is null)
        {
            return null;
        }

        if (year < now.Year)
        {
            return $"The year {year} has passed";
        }

        return CronExpression.TryParse($"0 0 0 1 1 ? {year}", out _) ? null : $"Quartz cannot plan as far ahead as the year {year}";
    }

    /// <summary>
    /// The same when the year has begun and all times that fit have passed
    /// </summary>
    public static string DescribeRestOfYear(int year) => $"No time is left in {year} that fits this schedule";

    /// <summary>
    /// The message for an interval that is so long that Quartz never finds the second run
    /// </summary>
    public static string DescribeSingleRun(ScheduleSpec spec) =>
        $"Quartz plans about {FittingTimes.YearsAhead} years ahead, so \"{PhraseWriter.Write(spec)}\" would run only once.";

    /// <summary>
    /// Whether the second run is always further ahead than Quartz plans
    /// </summary>
    public static bool IsTooLong(ScheduleSpec spec) => spec.Interval * spec.Unit switch
    {
        IntervalUnit.Seconds => 1 / (365.25 * 86400),
        IntervalUnit.Minutes => 1 / (365.25 * 1440),
        IntervalUnit.Hours => 1 / (365.25 * 24),
        IntervalUnit.Days => 1 / 365.25,
        IntervalUnit.Weeks => 7 / 365.25,
        IntervalUnit.Months => 1 / 12d,
        _ => 1
    } > FittingTimes.YearsAhead;

    private static ParseResult<QuartzSchedulePlan>.Success Accept(
        IScheduleBuilder schedule, Instant? start, Func<TimeSpan> shortestGap, ParseWarning? warning) =>
        new(new QuartzSchedulePlan(schedule, start?.ToDateTimeOffset(), shortestGap)) { Warnings = warning is null ? [] : [warning] };
}
