using HumanCron.Abstractions;
using HumanCron.Cron;
using HumanCron.Models;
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
/// - CronExplainer: Unix cron → text in the server's or the reader's time zone, or an error
/// </remarks>
public sealed class UnixCronConverter : IHumanCronConverter
{
    private readonly CronTranslator _translator;
    private readonly CronExplainer _explainer;
    private readonly DateTimeZone _localTimeZone;

    /// <summary>
    /// Internal constructor for dependency injection (tests only)
    /// </summary>
    /// <param name="parser">Natural language parser (text → ScheduleSpec)</param>
    /// <param name="clock">Clock for date/time operations (SystemClock.Instance in production, FakeClock in tests)</param>
    /// <param name="localTimeZone">Server's local timezone for cron execution (GetSystemDefault() in production, explicit timezone in tests)</param>
    internal UnixCronConverter(IScheduleParser parser, IClock clock, DateTimeZone localTimeZone)
    {
        ArgumentNullException.ThrowIfNull(parser);
        ArgumentNullException.ThrowIfNull(clock);
        _localTimeZone = localTimeZone ?? throw new ArgumentNullException(nameof(localTimeZone));
        _translator = new CronTranslator(parser, clock, localTimeZone, CronDialect.Unix);
        _explainer = new CronExplainer(CronDialect.Unix, clock);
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
    /// <param name="naturalLanguage">Natural language schedule (e.g., "every day at 2pm")</param>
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
    public ParseResult<string> ToNaturalLanguage(string cronExpression) => _explainer.Explain(cronExpression);

    /// <inheritdoc/>
    public ParseResult<string> ToNaturalLanguage(string cronExpression, DateTimeZone readerTimeZone)
    {
        ArgumentNullException.ThrowIfNull(readerTimeZone);

        return _explainer.Explain(cronExpression, RunZone.OfServer(_localTimeZone), readerTimeZone);
    }
}
