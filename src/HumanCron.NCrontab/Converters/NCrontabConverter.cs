using System;
using HumanCron.Abstractions;
using HumanCron.Cron;
using HumanCron.Models;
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
/// - CronExplainer: NCrontab → text in the server's or the reader's time zone, or an error
/// NCrontab format: second minute hour day month dayOfWeek
/// </remarks>
public sealed class NCrontabConverter : INCrontabConverter
{
    private readonly CronTranslator _translator;
    private readonly CronExplainer _explainer;
    private readonly DateTimeZone _localTimeZone;

    /// <summary>
    /// Internal constructor for dependency injection (tests only)
    /// </summary>
    internal NCrontabConverter(IScheduleParser parser, IClock clock, DateTimeZone localTimeZone)
    {
        ArgumentNullException.ThrowIfNull(parser);
        ArgumentNullException.ThrowIfNull(clock);
        _localTimeZone = localTimeZone ?? throw new ArgumentNullException(nameof(localTimeZone));
        _translator = new CronTranslator(parser, clock, localTimeZone, CronDialect.NCrontab);
        _explainer = new CronExplainer(CronDialect.NCrontab, clock);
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
    public ParseResult<string> ToNaturalLanguage(string ncrontabExpression) => _explainer.Explain(ncrontabExpression);

    /// <inheritdoc/>
    public ParseResult<string> ToNaturalLanguage(string ncrontabExpression, DateTimeZone readerTimeZone)
    {
        ArgumentNullException.ThrowIfNull(readerTimeZone);

        return _explainer.Explain(ncrontabExpression, RunZone.OfServer(_localTimeZone), readerTimeZone);
    }
}
