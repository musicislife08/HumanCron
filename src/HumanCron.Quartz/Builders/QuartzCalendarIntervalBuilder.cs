using HumanCron.Cron;
using HumanCron.Models.Internal;
using HumanCron.Utilities;
using HumanCron.Validation;
using Quartz;
using System;
using NaturalIntervalUnit = HumanCron.Models.Internal.IntervalUnit;
using QuartzIntervalUnit = Quartz.IntervalUnit;

namespace HumanCron.Quartz;

/// <summary>
/// Builds the calendar intervals for uneven seconds, minutes and hours, such as every 45 minutes. They count real time
/// from the start of the trigger, also when the clocks change.
/// </summary>
internal static class QuartzCalendarIntervalBuilder
{
    /// <summary>
    /// What a calendar interval cannot do, or null when <see cref="Build"/> can build it. It has no days, hours or end.
    /// </summary>
    public static CompileRefusal? FindProblem(ScheduleSpec spec) =>
        TightestGapCalculator.IsPlainInterval(spec)
            ? null
            : IntervalAdvice.RefuseCombination(
                spec,
                $"Quartz can run something {PhraseWriter.Interval(spec)}, but not together with " +
                $"{(PhraseWriter.Limits(spec) is { } limits ? $"\"{limits}\"" : "chosen seconds")}.");

    public static CalendarIntervalScheduleBuilder Build(ScheduleSpec spec) => CalendarIntervalScheduleBuilder.Create()
        .WithInterval(spec.Interval, spec.Unit switch
        {
            NaturalIntervalUnit.Seconds => QuartzIntervalUnit.Second,
            NaturalIntervalUnit.Minutes => QuartzIntervalUnit.Minute,
            NaturalIntervalUnit.Hours => QuartzIntervalUnit.Hour,
            _ => throw new InvalidOperationException($"{spec.Unit} use a recurrence rule.")
        })
        .InTimeZone(TimeZoneConverter.ToTimeZoneInfo(spec.TimeZone));
}
