using HumanCron.Abstractions;
using HumanCron.Cron;
using HumanCron.Formatting;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using HumanCron.Validation;
using NodaTime;
using System;
using System.Linq;

namespace HumanCron.Converters.Unix;

/// <summary>
/// Bidirectional converter between natural language and Unix 5-part cron expressions
/// </summary>
/// <remarks>
/// Implements the core IHumanCronConverter interface using:
/// - NaturalLanguageParser: text → ScheduleSpec
/// - CronScheduleCompiler: ScheduleSpec → exactly when it runs, or an error
/// - CronZoneShifter: user's time zone → server's time zone
/// - CronRenderer: schedule → Unix cron
/// - UnixCronParser: Unix cron → ScheduleSpec
/// - NaturalLanguageFormatter: ScheduleSpec → text
/// </remarks>
public sealed class UnixCronConverter : IHumanCronConverter
{
    // Maximum input length to prevent DoS attacks via extremely long strings
    private const int MaxInputLength = 1000;

    private readonly IScheduleParser _parser;
    private readonly IScheduleFormatter _formatter;
    private readonly UnixCronParser _cronParser;
    private readonly IClock _clock;
    private readonly DateTimeZone _localTimeZone;

    /// <summary>
    /// Internal constructor for dependency injection (tests only)
    /// </summary>
    /// <param name="parser">Natural language parser (text → ScheduleSpec)</param>
    /// <param name="formatter">Natural language formatter (ScheduleSpec → text)</param>
    /// <param name="clock">Clock for date/time operations (SystemClock.Instance in production, FakeClock in tests)</param>
    /// <param name="localTimeZone">Server's local timezone for cron execution (GetSystemDefault() in production, explicit timezone in tests)</param>
    internal UnixCronConverter(IScheduleParser parser, IScheduleFormatter formatter, IClock clock, DateTimeZone localTimeZone)
    {
        _parser = parser ?? throw new ArgumentNullException(nameof(parser));
        _formatter = formatter ?? throw new ArgumentNullException(nameof(formatter));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _localTimeZone = localTimeZone ?? throw new ArgumentNullException(nameof(localTimeZone));
        _cronParser = new UnixCronParser();
    }

    /// <summary>
    /// Create a new Unix cron converter (production use)
    /// </summary>
    public static UnixCronConverter Create()
    {
        var localTimeZone = DateTimeZoneProviders.Tzdb.GetSystemDefault()
            ?? throw new InvalidOperationException(
                "Could not determine system timezone. NodaTime TZDB data may be corrupted.");

        return new UnixCronConverter(
            new NaturalLanguageParser(),
            new NaturalLanguageFormatter(),
            SystemClock.Instance,
            localTimeZone
        );
    }

    /// <inheritdoc/>
    public ParseResult<string> ToCron(string naturalLanguage)
    {
        return ToCron(naturalLanguage, (DateTimeZone?)null);
    }

    /// <summary>
    /// Convert natural language to Unix cron expression with timezone support
    /// </summary>
    /// <param name="naturalLanguage">Natural language schedule (e.g., "1d at 2pm")</param>
    /// <param name="userTimezone">
    /// User's timezone for interpreting times (null = use system timezone)
    /// Times are converted from user timezone to server timezone for Unix cron output
    /// Use IANA timezone IDs (e.g., DateTimeZoneProviders.Tzdb["America/New_York"])
    /// </param>
    /// <returns>ParseResult containing Unix cron expression or error</returns>
    /// <remarks>
    /// Unix cron does not store a time zone, so the schedule is moved to the server's zone with today's time
    /// difference. Monday 11pm in Phoenix is Tuesday 6am on a UTC server: "0 6 * * 2".
    ///
    /// - When the move cannot be written as cron, the result is an error.
    /// - When the time difference changes within a year, the result has a warning that says when and how the run
    ///   time moves. Zones that always stay the same time apart give no warning.
    /// - Quartz stores the zone with the schedule and needs no such move: see QuartzScheduleConverter.
    /// </remarks>
    public ParseResult<string> ToCron(string naturalLanguage, DateTimeZone? userTimezone)
    {
        return ToCron(naturalLanguage, new ScheduleParserOptions { TimeZone = userTimezone ?? _localTimeZone });
    }

    /// <inheritdoc/>
    public ParseResult<string> ToCron(string naturalLanguage, ScheduleParserOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(naturalLanguage))
        {
            return new ParseResult<string>.Error("Natural language input cannot be empty", ParseErrorReason.NotUnderstood);
        }

        if (naturalLanguage.Length > MaxInputLength)
        {
            return new ParseResult<string>.Error(
                $"Natural language input exceeds maximum length of {MaxInputLength} characters", ParseErrorReason.NotUnderstood);
        }

        // A suggestion must work in the same zones and above the same floor. It is checked by converting it,
        // and a conversion that only checks looks for no further suggestions.
        var check = new SuggestionTarget(CronDialect.Unix, _ => false);
        var suggestionOptions = options with { Mode = TranslationMode.Strict };
        var target = new SuggestionTarget(
            CronDialect.Unix, phrase => Translate(phrase, suggestionOptions, check) is ParseResult<string>.Success);

        return Translate(naturalLanguage, options, target);
    }

    private ParseResult<string> Translate(string phrase, ScheduleParserOptions options, SuggestionTarget target)
    {
        // Step 1: Parse natural language → ScheduleSpec
        var parseResult = _parser.Parse(phrase, options, target);
        if (parseResult is ParseResult<ScheduleSpec>.Error parseError)
        {
            return new ParseResult<string>.Error(parseError.Message, parseError.Reason);
        }

        var parsed = (ParseResult<ScheduleSpec>.Success)parseResult;

        // Step 2: Compile to exactly when it runs
        var compileResult = CronScheduleCompiler.Compile(parsed.Value, target);
        if (compileResult is ParseResult<CronSchedule>.Error compileError)
        {
            return new ParseResult<string>.Error(compileError.Message, compileError.Reason, compileError.Exception);
        }

        var schedule = ((ParseResult<CronSchedule>.Success)compileResult).Value;
        if (options.MinInterval is { } minInterval &&
            MinIntervalFloor.FindViolation(TightestGapCalculator.Calculate(schedule), minInterval, phrase) is { } violation)
        {
            return new ParseResult<string>.Error(violation, ParseErrorReason.BelowMinInterval);
        }

        // Before the time zone, because another time of day does not help when Unix cron lacks the day
        if (CronRenderer.FindUnsupportedPart(schedule, CronDialect.Unix) is { } unsupported)
        {
            return new ParseResult<string>.Error(unsupported, ParseErrorReason.NotSupportedByTarget);
        }

        // Step 3: Move to the server's zone and write it
        var userTimeZone = parsed.Value.TimeZone;
        var now = _clock.GetCurrentInstant();
        var shiftResult = CronZoneShifter.Shift(schedule, userTimeZone, _localTimeZone, now, CronDialect.Unix);
        if (shiftResult is ParseResult<CronSchedule>.Error shiftError)
        {
            return new ParseResult<string>.Error(shiftError.Message, shiftError.Reason, shiftError.Exception);
        }

        var shifted = ((ParseResult<CronSchedule>.Success)shiftResult).Value;
        if (CronRenderer.Render(shifted, CronDialect.Unix) is not ParseResult<string>.Success rendered)
        {
            throw new InvalidOperationException("A supported schedule stays supported in another time zone.");
        }

        // Dates and times in warnings are the user's own, so they describe the schedule before the move.
        ParseWarning?[] found =
        [
            .. parsed.Warnings,
            SkippedDateDetector.Detect(schedule),
            ClockChangeDetector.Detect(schedule, userTimeZone, _localTimeZone, now)
        ];

        return rendered with { Warnings = [.. found.OfType<ParseWarning>().Distinct()] };
    }

    /// <inheritdoc/>
    public ParseResult<string> ToNaturalLanguage(string cronExpression)
    {
        if (string.IsNullOrWhiteSpace(cronExpression))
        {
            return new ParseResult<string>.Error("Cron expression cannot be empty", ParseErrorReason.NotUnderstood);
        }

        if (cronExpression.Length > MaxInputLength)
        {
            return new ParseResult<string>.Error(
                $"Cron expression exceeds maximum length of {MaxInputLength} characters", ParseErrorReason.NotUnderstood);
        }

        // Step 1: Parse Unix cron → ScheduleSpec
        var parseResult = _cronParser.Parse(cronExpression);
        if (parseResult is ParseResult<ScheduleSpec>.Error parseError)
        {
            return new ParseResult<string>.Error(
                $"Failed to parse cron expression: {parseError.Message}", parseError.Reason, parseError.Exception);
        }

        var parsed = (ParseResult<ScheduleSpec>.Success)parseResult;

        // Step 2: Format ScheduleSpec → natural language
        var naturalLanguage = _formatter.Format(parsed.Value);
        return new ParseResult<string>.Success(naturalLanguage) { Warnings = parsed.Warnings };
    }
}
