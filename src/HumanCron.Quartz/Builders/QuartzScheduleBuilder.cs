using HumanCron.Abstractions;
using HumanCron.Cron;
using HumanCron.Cron.Days;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using HumanCron.Utilities;
using HumanCron.Validation;
using NodaTime;
using Quartz;
using System;
using System.Linq;
using CronModelBuilder = HumanCron.Cron.CronScheduleBuilder;
using IntervalUnit = HumanCron.Models.Internal.IntervalUnit;
using QuartzCronScheduleBuilder = Quartz.CronScheduleBuilder;

namespace HumanCron.Quartz;

/// <summary>
/// Chooses the first kind of Quartz schedule that runs exactly when a phrase says: cron, then a recurrence rule for
/// uneven days, weeks, months and years, then a calendar interval for uneven seconds, minutes and hours
/// </summary>
internal sealed class QuartzScheduleBuilder : IQuartzScheduleBuilder
{
    private readonly IClock _clock;

    /// <summary>
    /// Create a new QuartzScheduleBuilder (production use)
    /// </summary>
    internal static QuartzScheduleBuilder Create() => new(SystemClock.Instance);

    /// <param name="clock">Decides the next time that fits, and which years have passed</param>
    internal QuartzScheduleBuilder(IClock clock)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    /// <inheritdoc/>
    public ParseResult<QuartzSchedulePlan> Build(ScheduleSpec spec) => CreateTranslator(new NaturalLanguageParser()).Translate(spec);

    /// <summary>
    /// The steps from a phrase to a schedule. The floor applies to the real gap between runs, not to the wording:
    /// "every 2 weeks on monday,thursday" runs at least 3 days apart.
    /// </summary>
    internal PhraseTranslator<QuartzSchedulePlan> CreateTranslator(IScheduleParser parser) =>
        new(parser, CronDialect.Quartz, Build, checksPhrase: false);

    private ParseResult<QuartzSchedulePlan> Build(ScheduleSpec spec, SuggestionTarget target, MinIntervalFloor? floor)
    {
        if (!TimeZoneConverter.TryToTimeZoneInfo(spec.TimeZone, out _))
        {
            return Refuse(
                $"Quartz cannot use the time zone '{spec.TimeZone.Id}' because this computer does not recognize it. " +
                "Use a named time zone such as 'America/New_York'.");
        }

        var now = _clock.GetCurrentInstant().InZone(spec.TimeZone);
        var largest = IntervalUnits.InLargestUnit(spec);

        // "every 7 days on monday" is every Monday
        var simplified = largest is { Unit: IntervalUnit.Weeks, Interval: 1 } && DayRuleReader.OfWeek(spec).Count > 0
            ? largest
            : IntervalUnits.Simplify(spec);
        if (CompileRules.IsEven(simplified))
        {
            return BuildCron(simplified, now, target, floor);
        }

        if ((CompileRules.FindContradiction(spec, target) ?? CompileRules.FindContradiction(largest, target)) is { } contradiction)
        {
            return Refuse(CronScheduleCompiler.Explain(contradiction, spec, target));
        }

        if (FindUnusableYear(spec.Year, now) is { } year)
        {
            return Refuse(year);
        }

        if (ApproximateYears(largest) > FittingTimes.YearsAhead)
        {
            return RefuseSingleRun(spec);
        }

        return largest.Unit < IntervalUnit.Days
            ? BuildCalendarInterval(spec, largest, now, target, floor)
            : BuildRecurrence(spec, largest, now, target, floor);
    }

    private static ParseResult<QuartzSchedulePlan> BuildCron(
        ScheduleSpec spec, ZonedDateTime now, SuggestionTarget target, MinIntervalFloor? floor)
    {
        var compileResult = CronScheduleCompiler.Compile(spec, target);
        if (compileResult is not ParseResult<CronSchedule>.Success compiled)
        {
            var error = (ParseResult<CronSchedule>.Error)compileResult;
            return new ParseResult<QuartzSchedulePlan>.Error(error.Message, error.Reason, error.Exception);
        }

        var schedule = compiled.Value.RunBy(CronDialect.Quartz);
        if (FindUnusableYear(schedule.Year, now) is { } year)
        {
            return Refuse(year);
        }

        if (schedule.Year is { } lastYear && FittingTimes.FindNext(schedule, now) is null)
        {
            return RefuseRestOfYear(lastYear);
        }

        if (floor?.FindViolation(TightestGapCalculator.Calculate(schedule)) is { } violation)
        {
            return new ParseResult<QuartzSchedulePlan>.Error(violation, ParseErrorReason.BelowMinInterval);
        }

        var renderResult = CronRenderer.Render(schedule, CronDialect.Quartz);
        if (renderResult is not ParseResult<string>.Success rendered)
        {
            var error = (ParseResult<string>.Error)renderResult;
            return new ParseResult<QuartzSchedulePlan>.Error(error.Message, error.Reason, error.Exception);
        }

        var builder = QuartzCronScheduleBuilder.Create(rendered.Value).InTimeZone(TimeZoneConverter.ToTimeZoneInfo(spec.TimeZone));
        return Accept(builder, null, SkippedDateDetector.Detect(schedule, CronDialect.Quartz));
    }

    private static ParseResult<QuartzSchedulePlan> BuildRecurrence(
        ScheduleSpec spec, ScheduleSpec largest, ZonedDateTime now, SuggestionTarget target, MinIntervalFloor? floor)
    {
        var recurrence = QuartzRecurrence.Create(largest);
        if ((QuartzRecurrenceBuilder.FindProblem(spec, recurrence) ??
             CompileRules.FindProblemInResult(spec, recurrence.Fitting, target)) is { } problem)
        {
            return Refuse(CronScheduleCompiler.Explain(problem, spec, target));
        }

        if (recurrence.FindFirstRun(now) is not { } firstRun)
        {
            return spec.Year is { } year ? RefuseRestOfYear(year) : RefuseSingleRun(spec);
        }

        // Quartz fails when it looks for the next run and finds none. An end of the year prevents that.
        var dates = recurrence.Dates(firstRun.Date);
        if (spec.Year is null && !dates.Skip(1).Any())
        {
            return RefuseSingleRun(spec);
        }

        if (floor is not null)
        {
            // Without a start time, the caller decides from which day it counts, so the shortest months apply.
            var gap = recurrence.NamesStart ? TightestGapCalculator.Calculate(recurrence.Fitting, dates) : TightestGapCalculator.Calculate(largest);
            if (floor.FindViolation(gap) is { } violation)
            {
                return new ParseResult<QuartzSchedulePlan>.Error(violation, ParseErrorReason.BelowMinInterval);
            }
        }

        return Accept(
            QuartzRecurrenceBuilder.Build(recurrence, spec.TimeZone),
            recurrence.NamesStart ? recurrence.StartFor(firstRun, spec.TimeZone) : null,
            SkippedDateDetector.Detect(recurrence.WithReachedMonths(firstRun.Date), CronDialect.Quartz));
    }

    private static ParseResult<QuartzSchedulePlan> BuildCalendarInterval(
        ScheduleSpec spec, ScheduleSpec largest, ZonedDateTime now, SuggestionTarget target, MinIntervalFloor? floor)
    {
        if (QuartzCalendarIntervalBuilder.FindProblem(spec) is { } problem)
        {
            return Refuse(CronScheduleCompiler.Explain(problem, spec, target));
        }

        // The gap of a plain interval is the interval
        if (floor?.FindViolation(TightestGapCalculator.Calculate(largest)) is { } violation)
        {
            return new ParseResult<QuartzSchedulePlan>.Error(violation, ParseErrorReason.BelowMinInterval);
        }

        Instant? start = null;
        if (spec.TimeOfDay is not null)
        {
            var everyDayAtThatTime = CronModelBuilder.Build(
                new ScheduleSpec { Interval = 1, Unit = IntervalUnit.Days, TimeOfDay = spec.TimeOfDay, TimeZone = spec.TimeZone });
            start = FittingTimes.FindNext(everyDayAtThatTime, now, mustExist: true)?.InZoneLeniently(spec.TimeZone).ToInstant();
        }

        return Accept(QuartzCalendarIntervalBuilder.Build(largest), start, null);
    }

    /// <summary>
    /// A year that has passed, or that Quartz does not accept yet
    /// </summary>
    private static string? FindUnusableYear(int? year, ZonedDateTime now)
    {
        if (year is null)
        {
            return null;
        }

        if (year < now.Year)
        {
            return $"The year {year} has passed, so this would never run.";
        }

        return CronExpression.TryParse($"0 0 0 1 1 ? {year}", out _)
            ? null
            : $"Quartz cannot plan as far ahead as the year {year}, so this would never run.";
    }

    private static double ApproximateYears(ScheduleSpec spec) => spec.Interval * spec.Unit switch
    {
        IntervalUnit.Seconds => 1 / (365.25 * 86400),
        IntervalUnit.Minutes => 1 / (365.25 * 1440),
        IntervalUnit.Hours => 1 / (365.25 * 24),
        IntervalUnit.Days => 1 / 365.25,
        IntervalUnit.Weeks => 7 / 365.25,
        IntervalUnit.Months => 1 / 12d,
        _ => 1
    };

    private static ParseResult<QuartzSchedulePlan> Accept(IScheduleBuilder schedule, Instant? start, ParseWarning? warning) =>
        new ParseResult<QuartzSchedulePlan>.Success(new QuartzSchedulePlan(schedule, start?.ToDateTimeOffset()))
        {
            Warnings = warning is null ? [] : [warning]
        };

    private static ParseResult<QuartzSchedulePlan> Refuse(string message) =>
        new ParseResult<QuartzSchedulePlan>.Error(message, ParseErrorReason.NotSupportedByTarget);

    private static ParseResult<QuartzSchedulePlan> RefuseRestOfYear(int year) =>
        Refuse($"No time is left in {year} that fits this schedule, so this would never run.");

    private static ParseResult<QuartzSchedulePlan> RefuseSingleRun(ScheduleSpec spec) =>
        Refuse($"Quartz plans about {FittingTimes.YearsAhead} years ahead, so \"{PhraseWriter.Write(spec)}\" would run only once.");
}
