using System;
using HumanCron.Abstractions;
using HumanCron.Cron;
using HumanCron.Formatting;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.NCrontab.Abstractions;
using HumanCron.Parsing;
using NodaTime;

namespace HumanCron.NCrontab.Converters;

/// <summary>
/// Bidirectional converter between natural language and NCrontab 6-field cron expressions
/// </summary>
/// <remarks>
/// Implements the INCrontabConverter interface using:
/// - CronTranslator: text → NCrontab in the server's time zone, or an error
/// - NCrontabParser: NCrontab cron → ScheduleSpec
/// - NaturalLanguageFormatter: ScheduleSpec → text
/// NCrontab format: second minute hour day month dayOfWeek
/// </remarks>
public sealed class NCrontabConverter : INCrontabConverter
{
    private readonly CronTranslator _translator;
    private readonly IScheduleFormatter _formatter;
    private readonly NCrontabParser _cronParser;
    private readonly DateTimeZone _localTimeZone;

    /// <summary>
    /// Internal constructor for dependency injection (tests only)
    /// </summary>
    internal NCrontabConverter(IScheduleParser parser, IScheduleFormatter formatter, IClock clock, DateTimeZone localTimeZone)
    {
        ArgumentNullException.ThrowIfNull(parser);
        ArgumentNullException.ThrowIfNull(clock);
        _formatter = formatter ?? throw new ArgumentNullException(nameof(formatter));
        _localTimeZone = localTimeZone ?? throw new ArgumentNullException(nameof(localTimeZone));
        _translator = new CronTranslator(parser, clock, localTimeZone, CronDialect.NCrontab);
        _cronParser = new NCrontabParser();
    }

    /// <summary>
    /// Create a new NCrontab converter (production use)
    /// </summary>
    public static NCrontabConverter Create()
    {
        var localTimeZone = DateTimeZoneProviders.Tzdb.GetSystemDefault()
            ?? throw new InvalidOperationException(
                "Could not determine system timezone. NodaTime TZDB data may be corrupted.");

        return new NCrontabConverter(
            new NaturalLanguageParser(),
            new NaturalLanguageFormatter(),
            SystemClock.Instance,
            localTimeZone
        );
    }

    /// <inheritdoc/>
    public ParseResult<string> ToNCrontab(string naturalLanguage)
    {
        return ToNCrontab(naturalLanguage, (DateTimeZone?)null);
    }

    /// <inheritdoc/>
    public ParseResult<string> ToNCrontab(string naturalLanguage, DateTimeZone? userTimezone)
    {
        return ToNCrontab(naturalLanguage, new ScheduleParserOptions { TimeZone = userTimezone ?? _localTimeZone });
    }

    /// <inheritdoc/>
    public ParseResult<string> ToNCrontab(string naturalLanguage, ScheduleParserOptions options)
    {
        return _translator.Translate(naturalLanguage, options);
    }

    /// <inheritdoc/>
    public ParseResult<string> ToNaturalLanguage(string ncrontabExpression)
    {
        if (string.IsNullOrWhiteSpace(ncrontabExpression))
        {
            return new ParseResult<string>.Error("NCrontab expression cannot be empty", ParseErrorReason.NotUnderstood);
        }

        if (ncrontabExpression.Length > CronTranslator.MaxInputLength)
        {
            return new ParseResult<string>.Error(
                $"NCrontab expression exceeds maximum length of {CronTranslator.MaxInputLength} characters", ParseErrorReason.NotUnderstood);
        }

        // Step 1: Parse NCrontab cron → ScheduleSpec
        var parseResult = _cronParser.Parse(ncrontabExpression);
        if (parseResult is ParseResult<ScheduleSpec>.Error parseError)
        {
            return new ParseResult<string>.Error(
                $"Failed to parse NCrontab expression: {parseError.Message}", parseError.Reason, parseError.Exception);
        }

        var parsed = (ParseResult<ScheduleSpec>.Success)parseResult;

        // Step 2: Format ScheduleSpec → natural language
        var naturalLanguage = _formatter.Format(parsed.Value);
        return new ParseResult<string>.Success(naturalLanguage) { Warnings = parsed.Warnings };
    }
}
