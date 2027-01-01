using HumanCron.Abstractions;
using HumanCron.Cron.Relaxed;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using HumanCron.Validation;
using NodaTime;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Turns a phrase into the cron text of a scheduler. In strict mode the result runs exactly when the phrase says, or there
/// is an error. In relaxed mode it is the closest schedule, with a warning for each change. Only the dialect differs between schedulers, and whether they store a time zone.
/// </summary>
internal sealed class CronTranslator
{
    /// <summary>
    /// Longer text is refused before it is read, to prevent DoS attacks via extremely long strings
    /// </summary>
    public const int MaxInputLength = 1000;

    private readonly IClock _clock;
    private readonly DateTimeZone? _serverTimeZone;
    private readonly CronDialect _dialect;
    private readonly PhraseTranslator<string> _translator;

    /// <param name="parser">Reads the phrase</param>
    /// <param name="clock">Decides which time difference between the zones applies</param>
    /// <param name="serverTimeZone">
    /// The zone the scheduler runs in, or null when it stores the user's zone with each job. Then nothing is moved.
    /// </param>
    /// <param name="dialect">What the scheduler's cron text can say</param>
    public CronTranslator(IScheduleParser parser, IClock clock, DateTimeZone? serverTimeZone, CronDialect dialect)
    {
        _clock = clock;
        _serverTimeZone = serverTimeZone;
        _dialect = dialect;
        _translator = new PhraseTranslator<string>(parser, dialect, Translate);
    }

    public ParseResult<string> Translate(string phrase, ScheduleParserOptions options) => _translator.Translate(phrase, options);

    /// <summary>
    /// For schedules that were not written as a phrase, such as those of the fluent builder
    /// </summary>
    public ParseResult<string> Translate(ScheduleSpec spec) => _translator.Translate(spec);

    private ParseResult<string> Translate(ScheduleSpec spec, TranslationMode mode, SuggestionTarget target, MinIntervalFloor? floor) =>
        mode == TranslationMode.Relaxed ? TranslateRelaxed(spec, floor) : TranslateStrict(spec, target, floor);

    /// <summary>
    /// The only reason to refuse is a schedule below the floor, which is checked in the form that runs in the end
    /// </summary>
    private ParseResult<string> TranslateRelaxed(ScheduleSpec spec, MinIntervalFloor? floor)
    {
        var relaxed = ScheduleRelaxer.Relax(spec, _dialect);
        var runTimeZone = RunZone.OfServer(_serverTimeZone ?? spec.TimeZone);
        var now = _clock.GetCurrentInstant();
        var moved = CronZoneShifter.ShiftToNearest(relaxed.Schedule, spec.TimeZone, runTimeZone, now, _dialect);
        var adjustment = new Adjustment(
            [.. relaxed.Problems, .. moved.Problems], ScheduleDescription.Describe(moved.ForUser, relaxed.NamesMidnight, moved.Late));

        return floor?.FindViolation(TightestGapCalculator.Calculate(moved.OnServer), adjustment) is { } violation
            ? new ParseResult<string>.Error(violation, ParseErrorReason.BelowMinInterval)
            : Render(
                moved.OnServer, adjustment.Warnings, SkippedDateDetector.Detect(moved.ForUser, _dialect),
                ClockChangeDetector.Detect(moved.ForUser, spec.TimeZone, runTimeZone, now, moved.Late));
    }

    private ParseResult<string> TranslateStrict(ScheduleSpec spec, SuggestionTarget target, MinIntervalFloor? floor)
    {
        // Step 1: Compile to exactly when it runs
        var compileResult = CronScheduleCompiler.Compile(spec, target);
        if (compileResult is ParseResult<CronSchedule>.Error compileError)
        {
            return new ParseResult<string>.Error(compileError.Message, compileError.Reason, compileError.Exception);
        }

        var schedule = DayRelaxer.WithKnownLastDay(((ParseResult<CronSchedule>.Success)compileResult).Value, _dialect);
        if (floor?.FindViolation(TightestGapCalculator.Calculate(schedule)) is { } violation)
        {
            return new ParseResult<string>.Error(violation, ParseErrorReason.BelowMinInterval);
        }

        // Before the time zone, because another time of day does not help when the scheduler lacks the day
        if (CronRenderer.FindUnsupportedPart(schedule, _dialect) is { } unsupported)
        {
            return new ParseResult<string>.Error(unsupported, ParseErrorReason.NotSupportedByTarget);
        }

        // Step 2: Move to the server's zone and write it
        var userTimeZone = spec.TimeZone;
        var runTimeZone = RunZone.OfServer(_serverTimeZone ?? userTimeZone);
        var now = _clock.GetCurrentInstant();
        var shiftResult = CronZoneShifter.Shift(schedule, userTimeZone, runTimeZone, now, _dialect);
        if (shiftResult is ParseResult<CronSchedule>.Error shiftError)
        {
            return new ParseResult<string>.Error(shiftError.Message, shiftError.Reason, shiftError.Exception);
        }

        var shifted = ((ParseResult<CronSchedule>.Success)shiftResult).Value;

        // Dates and times in warnings are the user's own, so they describe the schedule before the move.
        return Render(
            shifted, [], SkippedDateDetector.Detect(schedule, _dialect), ClockChangeDetector.Detect(schedule, userTimeZone, runTimeZone, now));
    }

    private ParseResult<string> Render(CronSchedule onServer, IReadOnlyList<ParseWarning> adjusted, params ParseWarning?[] others) =>
        CronRenderer.Render(onServer, _dialect) is ParseResult<string>.Success rendered
            ? rendered with { Warnings = [.. adjusted, .. others.OfType<ParseWarning>()] }
            : throw new InvalidOperationException("A supported schedule stays supported in another time zone.");
}
