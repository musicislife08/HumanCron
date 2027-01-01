using HumanCron.Abstractions;
using HumanCron.Cron;
using HumanCron.Formatting;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using NodaTime;
using System;

namespace HumanCron.Converters.Unix;

/// <summary>
/// Bidirectional converter between natural language and Unix 5-part cron expressions
/// </summary>
/// <remarks>
/// Implements the core IHumanCronConverter interface using:
/// - CronTranslator: text → Unix cron in the server's time zone, or an error
/// - UnixCronParser: Unix cron → ScheduleSpec
/// - NaturalLanguageFormatter: ScheduleSpec → text
/// </remarks>
public sealed class UnixCronConverter : IHumanCronConverter
{
    private readonly CronTranslator _translator;
    private readonly IScheduleFormatter _formatter;
    private readonly UnixCronParser _cronParser;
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
        ArgumentNullException.ThrowIfNull(parser);
        ArgumentNullException.ThrowIfNull(clock);
        _formatter = formatter ?? throw new ArgumentNullException(nameof(formatter));
        _localTimeZone = localTimeZone ?? throw new ArgumentNullException(nameof(localTimeZone));
        _translator = new CronTranslator(parser, clock, localTimeZone, CronDialect.Unix);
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
        return _translator.Translate(naturalLanguage, options);
    }

    /// <inheritdoc/>
    public ParseResult<string> ToNaturalLanguage(string cronExpression)
    {
        if (string.IsNullOrWhiteSpace(cronExpression))
        {
            return new ParseResult<string>.Error("Cron expression cannot be empty", ParseErrorReason.NotUnderstood);
        }

        if (cronExpression.Length > CronTranslator.MaxInputLength)
        {
            return new ParseResult<string>.Error(
                $"Cron expression exceeds maximum length of {CronTranslator.MaxInputLength} characters", ParseErrorReason.NotUnderstood);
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
