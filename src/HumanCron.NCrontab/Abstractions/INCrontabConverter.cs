using HumanCron.Models;
using HumanCron.Parsing;
using NodaTime;

namespace HumanCron.NCrontab.Abstractions;

/// <summary>
/// Bidirectional converter between natural language and NCrontab 6-field cron expressions
/// </summary>
/// <remarks>
/// NCrontab format: {second} {minute} {hour} {day-of-month} {month} {day-of-week}
/// ToNCrontab always writes all 6 fields. ToNaturalLanguage also reads 5 fields, which have no seconds.
/// Used by Azure Functions Timer Triggers and other NCrontab-based systems. Hangfire has more features and keeps a
/// time zone with each job: use IHangfireCronConverter in HumanCron.Hangfire for it.
/// </remarks>
public interface INCrontabConverter
{
    /// <summary>
    /// Convert natural language to NCrontab expression (6-field format)
    /// </summary>
    /// <param name="naturalLanguage">Natural language schedule (e.g., "every 30 seconds", "every day at 2pm")</param>
    /// <returns>ParseResult containing an NCrontab expression, which always has 6 fields with the seconds first, or an error</returns>
    ParseResult<string> ToNCrontab(string naturalLanguage);

    /// <summary>
    /// Convert natural language to NCrontab expression with timezone support
    /// </summary>
    /// <param name="naturalLanguage">Natural language schedule</param>
    /// <param name="userTimezone">User's timezone for interpreting times (null = use system timezone)</param>
    /// <returns>ParseResult containing an NCrontab expression, which always has 6 fields with the seconds first, or an error</returns>
    ParseResult<string> ToNCrontab(string naturalLanguage, DateTimeZone? userTimezone);

    /// <summary>
    /// Convert natural language to NCrontab expression, with full parser options
    /// (timezone and/or a MinInterval floor)
    /// </summary>
    /// <param name="naturalLanguage">Natural language schedule</param>
    /// <param name="options">
    /// Parser options. Unlike the DateTimeZone? overload, options.TimeZone is used exactly
    /// as given (default = system timezone) - there is no per-converter local-timezone
    /// fallback once you pass this object yourself, matching System.Text.Json's
    /// JsonSerializerOptions.
    /// </param>
    /// <returns>ParseResult containing an NCrontab expression, which always has 6 fields with the seconds first, or an Error if MinInterval is set and violated</returns>
    /// <example>
    /// <code>
    /// var options = new ScheduleParserOptions { MinInterval = TimeSpan.FromMinutes(15) };
    /// var result = converter.ToNCrontab("every 5 seconds", options); // Error: runs more often than 15 minutes
    /// </code>
    /// </example>
    ParseResult<string> ToNCrontab(string naturalLanguage, ScheduleParserOptions options);

    /// <summary>
    /// Say when an NCrontab expression runs, in the time of the server
    /// </summary>
    /// <param name="ncrontabExpression">NCrontab expression with 6 fields. Text with 5 fields is read as one without seconds: it runs on the full minute.</param>
    /// <returns>
    /// A phrase that runs at exactly the same times. When there is none, an Error with the reason NotSupportedByTarget, whose message
    /// says in plain words when it runs. Text that is not valid is an Error with the reason NotUnderstood.
    /// </returns>
    ParseResult<string> ToNaturalLanguage(string ncrontabExpression);

    /// <summary>
    /// Say when an NCrontab expression runs, in the time of whoever reads it
    /// </summary>
    /// <param name="ncrontabExpression">NCrontab expression with 6 fields. Text with 5 fields is read as one without seconds: it runs on the full minute.</param>
    /// <param name="readerTimeZone">The reader's timezone. Hours and days both move.</param>
    /// <returns>
    /// A phrase in the reader's time, with a ClockChange warning when the difference to the server's timezone changes during the year. An Error
    /// when no phrase says it exactly in the reader's time.
    /// </returns>
    ParseResult<string> ToNaturalLanguage(string ncrontabExpression, DateTimeZone readerTimeZone);
}
