using HumanCron.Abstractions;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using HumanCron.Validation;
using NodaTime;
using System;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Turns a phrase into the cron text of a scheduler. The result runs exactly when the phrase says, or there is an
/// error. Only the dialect differs between schedulers, and whether they store a time zone.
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

    private ParseResult<string> Translate(ScheduleSpec spec, SuggestionTarget target, MinIntervalFloor? floor)
    {
        // Step 1: Compile to exactly when it runs
        var compileResult = CronScheduleCompiler.Compile(spec, target);
        if (compileResult is ParseResult<CronSchedule>.Error compileError)
        {
            return new ParseResult<string>.Error(compileError.Message, compileError.Reason, compileError.Exception);
        }

        var schedule = ((ParseResult<CronSchedule>.Success)compileResult).Value;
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
        var runTimeZone = _serverTimeZone ?? userTimeZone;
        var now = _clock.GetCurrentInstant();
        var shiftResult = CronZoneShifter.Shift(schedule, userTimeZone, runTimeZone, now, _dialect);
        if (shiftResult is ParseResult<CronSchedule>.Error shiftError)
        {
            return new ParseResult<string>.Error(shiftError.Message, shiftError.Reason, shiftError.Exception);
        }

        var shifted = ((ParseResult<CronSchedule>.Success)shiftResult).Value;
        if (CronRenderer.Render(shifted, _dialect) is not ParseResult<string>.Success rendered)
        {
            throw new InvalidOperationException("A supported schedule stays supported in another time zone.");
        }

        // Dates and times in warnings are the user's own, so they describe the schedule before the move.
        ParseWarning?[] found =
        [
            SkippedDateDetector.Detect(schedule, _dialect),
            ClockChangeDetector.Detect(schedule, userTimeZone, runTimeZone, now)
        ];

        return rendered with { Warnings = [.. found.OfType<ParseWarning>()] };
    }
}
