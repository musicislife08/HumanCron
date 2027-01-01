using HumanCron.Abstractions;
using HumanCron.Cron;
using HumanCron.Cron.Days;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using HumanCron.Utilities;
using HumanCron.Validation;
using NodaTime;
using System;
using System.Linq;
using IntervalUnit = HumanCron.Models.Internal.IntervalUnit;

namespace HumanCron.Quartz;

/// <summary>
/// Chooses the first kind of Quartz schedule that runs exactly when a phrase says: cron, then a recurrence rule for
/// uneven days, weeks, months and years, then a calendar interval for uneven seconds, minutes and hours. In relaxed mode,
/// <see cref="QuartzRelaxer"/> chooses the closest one.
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
    /// The steps from a phrase to a schedule
    /// </summary>
    internal PhraseTranslator<QuartzSchedulePlan> CreateTranslator(IScheduleParser parser) =>
        new(parser, CronDialect.Quartz, Build);

    private ParseResult<QuartzSchedulePlan> Build(ScheduleSpec spec, TranslationMode mode, SuggestionTarget target, MinIntervalFloor? floor)
    {
        var now = _clock.GetCurrentInstant().InZone(spec.TimeZone);
        if (mode == TranslationMode.Relaxed)
        {
            var relaxed = QuartzRelaxer.Relax(spec, now);
            return CheckFloor(
                relaxed.Plan with { Warnings = [.. relaxed.Adjustment.Warnings, .. relaxed.Plan.Warnings] }, floor, relaxed.Adjustment);
        }

        var result = BuildExact(spec, now, target);
        return result is ParseResult<QuartzSchedulePlan>.Success exact ? CheckFloor(exact, floor) : result;
    }

    private static ParseResult<QuartzSchedulePlan> CheckFloor(
        ParseResult<QuartzSchedulePlan>.Success plan, MinIntervalFloor? floor, Adjustment? adjustment = null) =>
        floor?.FindViolation(plan.Value.ShortestGap(), adjustment) is { } violation
            ? new ParseResult<QuartzSchedulePlan>.Error(violation, ParseErrorReason.BelowMinInterval)
            : plan;

    private static ParseResult<QuartzSchedulePlan> BuildExact(ScheduleSpec spec, ZonedDateTime now, SuggestionTarget target)
    {
        if (!TimeZoneConverter.TryToTimeZoneInfo(spec.TimeZone, out _))
        {
            return Refuse(
                $"Quartz cannot use the time zone '{spec.TimeZone.Id}' because this computer does not recognize it. " +
                "Use a named time zone such as 'America/New_York'.");
        }

        var largest = IntervalUnits.InLargestUnit(spec);
        var simplified = Simplify(spec);
        if (CompileRules.IsEven(simplified))
        {
            return BuildCron(simplified, now, target);
        }

        if ((CompileRules.FindContradiction(spec, target) ?? CompileRules.FindContradiction(largest, target)) is { } contradiction)
        {
            return Refuse(CronScheduleCompiler.Explain(contradiction, spec, target));
        }

        if (QuartzPlanner.FindUnusableYear(spec.Year, now) is { } year)
        {
            return RefuseYear(year);
        }

        if (QuartzPlanner.IsTooLong(largest))
        {
            return Refuse(QuartzPlanner.DescribeSingleRun(spec));
        }

        if (largest.Unit >= IntervalUnit.Days)
        {
            return BuildRecurrence(spec, largest, now, target);
        }

        return QuartzCalendarIntervalBuilder.FindProblem(spec) is { } problem
            ? Refuse(CronScheduleCompiler.Explain(problem, spec, target))
            : QuartzPlanner.PlanInterval(spec, now, spec.TimeZone);
    }

    /// <summary>
    /// "every 120 minutes" is every 2 hours, and "every 7 days on monday" is every Monday
    /// </summary>
    internal static ScheduleSpec Simplify(ScheduleSpec spec) =>
        IntervalUnits.InLargestUnit(spec) is { Unit: IntervalUnit.Weeks, Interval: 1 } weekly && DayRuleReader.OfWeek(spec).Count > 0
            ? weekly
            : IntervalUnits.Simplify(spec);

    private static ParseResult<QuartzSchedulePlan> BuildCron(ScheduleSpec spec, ZonedDateTime now, SuggestionTarget target)
    {
        var compileResult = CronScheduleCompiler.Compile(spec, target);
        if (compileResult is not ParseResult<CronSchedule>.Success compiled)
        {
            var error = (ParseResult<CronSchedule>.Error)compileResult;
            return new ParseResult<QuartzSchedulePlan>.Error(error.Message, error.Reason, error.Exception);
        }

        var schedule = compiled.Value.RunBy(CronDialect.Quartz);
        if (QuartzPlanner.FindUnusableYear(schedule.Year, now) is { } year)
        {
            return RefuseYear(year);
        }

        return schedule.Year is { } lastYear && FittingTimes.FindNext(schedule, now) is null
            ? RefuseYear(QuartzPlanner.DescribeRestOfYear(lastYear))
            : QuartzPlanner.PlanCron(schedule, spec.TimeZone);
    }

    private static ParseResult<QuartzSchedulePlan> BuildRecurrence(
        ScheduleSpec spec, ScheduleSpec largest, ZonedDateTime now, SuggestionTarget target)
    {
        var recurrence = QuartzRecurrence.Create(largest);
        if ((QuartzRecurrenceBuilder.FindProblem(spec, recurrence) ??
             CompileRules.FindProblemInResult(spec, recurrence.Fitting, target)) is { } problem)
        {
            return Refuse(CronScheduleCompiler.Explain(problem, spec, target));
        }

        if (recurrence.FindFirstRun(now) is not { } firstRun)
        {
            return spec.Year is { } year ? RefuseYear(QuartzPlanner.DescribeRestOfYear(year)) : Refuse(QuartzPlanner.DescribeSingleRun(spec));
        }

        return recurrence.RunsOnce(firstRun.Date)
            ? Refuse(QuartzPlanner.DescribeSingleRun(spec))
            : QuartzPlanner.PlanRecurrence(recurrence, firstRun, now, spec.TimeZone);
    }

    private static ParseResult<QuartzSchedulePlan> RefuseYear(string reason) => Refuse($"{reason}, so this would never run.");

    private static ParseResult<QuartzSchedulePlan> Refuse(string message) =>
        new ParseResult<QuartzSchedulePlan>.Error(message, ParseErrorReason.NotSupportedByTarget);
}
