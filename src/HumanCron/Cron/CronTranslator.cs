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
/// <param name="parser">Reads the phrase</param>
/// <param name="clock">Decides which time difference between the zones applies</param>
/// <param name="serverTimeZone">
/// The zone the scheduler runs in, or null when it stores the user's zone with each job. Then nothing is moved.
/// </param>
/// <param name="dialect">What the scheduler's cron text can say</param>
internal sealed class CronTranslator(IScheduleParser parser, IClock clock, DateTimeZone? serverTimeZone, CronDialect dialect)
{
    /// <summary>
    /// Longer text is refused before it is read, to prevent DoS attacks via extremely long strings
    /// </summary>
    public const int MaxInputLength = 1000;

    public ParseResult<string> Translate(string phrase, ScheduleParserOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(phrase))
        {
            return new ParseResult<string>.Error("Natural language input cannot be empty", ParseErrorReason.NotUnderstood);
        }

        return phrase.Length > MaxInputLength
            ? new ParseResult<string>.Error(
                $"Natural language input exceeds maximum length of {MaxInputLength} characters", ParseErrorReason.NotUnderstood)
            : Translate(phrase, options, CreateTarget(options));
    }

    /// <summary>
    /// For schedules that were not written as a phrase, such as those of the fluent builder
    /// </summary>
    public ParseResult<string> Translate(ScheduleSpec spec) =>
        Translate(new ParseResult<ScheduleSpec>.Success(spec), CreateTarget(new ScheduleParserOptions { TimeZone = spec.TimeZone }), _ => null);

    /// <summary>
    /// A suggestion must work in the same zones and above the same floor. It is checked by converting it,
    /// and a conversion that only checks looks for no further suggestions.
    /// </summary>
    private SuggestionTarget CreateTarget(ScheduleParserOptions options)
    {
        var check = new SuggestionTarget(dialect, _ => false);
        var suggestionOptions = options with { Mode = TranslationMode.Strict };
        return new SuggestionTarget(dialect, phrase => Translate(phrase, suggestionOptions, check) is ParseResult<string>.Success);
    }

    private ParseResult<string> Translate(string phrase, ScheduleParserOptions options, SuggestionTarget target) =>
        parser.Parse(phrase, options, target) switch
        {
            ParseResult<ScheduleSpec>.Success parsed => Translate(parsed, target, schedule => FindFloorViolation(schedule, options, phrase)),
            ParseResult<ScheduleSpec>.Error error => new ParseResult<string>.Error(error.Message, error.Reason),
            var result => throw new InvalidOperationException($"Unknown parse result: {result.GetType().Name}")
        };

    private static string? FindFloorViolation(CronSchedule schedule, ScheduleParserOptions options, string phrase) =>
        options.MinInterval is { } minInterval
            ? MinIntervalFloor.FindViolation(TightestGapCalculator.Calculate(schedule), minInterval, phrase)
            : null;

    private ParseResult<string> Translate(
        ParseResult<ScheduleSpec>.Success parsed, SuggestionTarget target, Func<CronSchedule, string?> findFloorViolation)
    {
        // Step 1: Compile to exactly when it runs
        var compileResult = CronScheduleCompiler.Compile(parsed.Value, target);
        if (compileResult is ParseResult<CronSchedule>.Error compileError)
        {
            return new ParseResult<string>.Error(compileError.Message, compileError.Reason, compileError.Exception);
        }

        var schedule = ((ParseResult<CronSchedule>.Success)compileResult).Value;
        if (findFloorViolation(schedule) is { } violation)
        {
            return new ParseResult<string>.Error(violation, ParseErrorReason.BelowMinInterval);
        }

        // Before the time zone, because another time of day does not help when the scheduler lacks the day
        if (CronRenderer.FindUnsupportedPart(schedule, dialect) is { } unsupported)
        {
            return new ParseResult<string>.Error(unsupported, ParseErrorReason.NotSupportedByTarget);
        }

        // Step 2: Move to the server's zone and write it
        var userTimeZone = parsed.Value.TimeZone;
        var runTimeZone = serverTimeZone ?? userTimeZone;
        var now = clock.GetCurrentInstant();
        var shiftResult = CronZoneShifter.Shift(schedule, userTimeZone, runTimeZone, now, dialect);
        if (shiftResult is ParseResult<CronSchedule>.Error shiftError)
        {
            return new ParseResult<string>.Error(shiftError.Message, shiftError.Reason, shiftError.Exception);
        }

        var shifted = ((ParseResult<CronSchedule>.Success)shiftResult).Value;
        if (CronRenderer.Render(shifted, dialect) is not ParseResult<string>.Success rendered)
        {
            throw new InvalidOperationException("A supported schedule stays supported in another time zone.");
        }

        // Dates and times in warnings are the user's own, so they describe the schedule before the move.
        ParseWarning?[] found =
        [
            .. parsed.Warnings,
            SkippedDateDetector.Detect(schedule, dialect),
            ClockChangeDetector.Detect(schedule, userTimeZone, runTimeZone, now)
        ];

        return rendered with { Warnings = [.. found.OfType<ParseWarning>().Distinct()] };
    }
}
