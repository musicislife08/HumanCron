using HumanCron.Models;
using HumanCron.Parsing;
using NodaTime;

namespace HumanCron.Abstractions;

/// <summary>
/// Bidirectional converter between natural language and Unix 5-part cron expressions
/// </summary>
/// <remarks>
/// Simple string-to-string API - no intermediate types exposed.
///
/// Examples:
/// - "every day at 2pm" → "0 14 * * *"
/// - "0 14 * * *" → "every day at 2pm"
/// - "every 30 minutes" → "*/30 * * * *"
/// - "every sunday at 3am" → "0 3 * * 0"
///
/// Unix 5-part cron format: minute hour day month dayOfWeek
/// </remarks>
public interface IHumanCronConverter
{
    /// <summary>
    /// Convert natural language to Unix 5-part cron expression
    /// </summary>
    /// <param name="naturalLanguage">Natural language schedule (e.g., "every day at 2pm")</param>
    /// <returns>Unix 5-part cron expression (e.g., "0 14 * * *")</returns>
    /// <example>
    /// <code>
    /// var result = converter.ToCron("every day at 2pm");
    /// if (result is ParseResult&lt;string&gt;.Success success)
    /// {
    ///     Console.WriteLine(success.Value); // "0 14 * * *"
    /// }
    /// </code>
    /// </example>
    ParseResult<string> ToCron(string naturalLanguage);

    /// <summary>
    /// Convert natural language to Unix 5-part cron expression with timezone support
    /// </summary>
    /// <param name="naturalLanguage">Natural language schedule (e.g., "every day at 2pm")</param>
    /// <param name="userTimezone">
    /// User's timezone for interpreting times (null = use system timezone)
    /// Times are converted from user timezone to server timezone for Unix cron output
    /// Use IANA timezone IDs (e.g., DateTimeZoneProviders.Tzdb["America/New_York"])
    /// </param>
    /// <returns>Unix 5-part cron expression (e.g., "0 14 * * *")</returns>
    ParseResult<string> ToCron(string naturalLanguage, DateTimeZone? userTimezone);

    /// <summary>
    /// Convert natural language to Unix 5-part cron expression, with full parser options
    /// (timezone and/or a MinInterval floor)
    /// </summary>
    /// <param name="naturalLanguage">Natural language schedule (e.g., "every day at 2pm")</param>
    /// <param name="options">
    /// Parser options. Unlike the DateTimeZone? overload, options.TimeZone is used exactly
    /// as given (default = system timezone) - there is no per-converter local-timezone
    /// fallback once you pass this object yourself, matching System.Text.Json's
    /// JsonSerializerOptions.
    /// </param>
    /// <returns>Unix 5-part cron expression, or an Error if MinInterval is set and violated</returns>
    /// <example>
    /// <code>
    /// var options = new ScheduleParserOptions { MinInterval = TimeSpan.FromMinutes(15) };
    /// var result = converter.ToCron("every 5 minutes", options); // Error: runs more often than 15 minutes
    /// </code>
    /// </example>
    ParseResult<string> ToCron(string naturalLanguage, ScheduleParserOptions options);

    /// <summary>
    /// Say when a Unix 5-part cron expression runs, in the time of the server
    /// </summary>
    /// <param name="cronExpression">Unix 5-part cron (e.g., "0 14 * * *"), or a nickname such as "@daily"</param>
    /// <returns>
    /// A phrase that runs at exactly the same times. When there is none, an Error with the reason NotSupportedByTarget, whose message
    /// says in plain words when it runs. Text that is not valid cron is an Error with the reason NotUnderstood.
    /// </returns>
    /// <example>
    /// <code>
    /// var result = converter.ToNaturalLanguage("0 14 * * *");
    /// if (result is ParseResult&lt;string&gt;.Success success)
    /// {
    ///     Console.WriteLine(success.Value); // "every day at 2pm"
    /// }
    /// </code>
    /// </example>
    ParseResult<string> ToNaturalLanguage(string cronExpression);

    /// <summary>
    /// Say when a Unix 5-part cron expression runs, in the time of whoever reads it
    /// </summary>
    /// <param name="cronExpression">Unix 5-part cron (e.g., "0 6 * * 2"), or a nickname such as "@daily"</param>
    /// <param name="readerTimeZone">
    /// The reader's timezone. Hours and days both move: 6am on Tuesday on a UTC server is "every monday at 11pm" in America/Phoenix.
    /// </param>
    /// <returns>
    /// A phrase in the reader's time, with a ClockChange warning when the difference to the server's timezone changes during the year. An Error
    /// when no phrase says it exactly in the reader's time.
    /// </returns>
    ParseResult<string> ToNaturalLanguage(string cronExpression, DateTimeZone readerTimeZone);
}
