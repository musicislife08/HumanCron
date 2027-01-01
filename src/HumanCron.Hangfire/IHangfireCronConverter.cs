using HumanCron.Models;
using HumanCron.Parsing;

namespace HumanCron.Hangfire;

/// <summary>
/// Converts natural language to a cron expression for Hangfire
/// </summary>
/// <remarks>
/// The expression has 5 fields: {minute} {hour} {day-of-month} {month} {day-of-week}. Schedules that use seconds have
/// one more field in front for them. Hangfire accepts both.
///
/// The times in the expression are exactly the ones in the phrase. Hangfire keeps a time zone with each job, so put
/// the zone they are meant in into <c>RecurringJobOptions.TimeZone</c>. Hangfire uses UTC when you do not.
/// </remarks>
/// <example>
/// <code>
/// if (converter.ToHangfireCron("every month on last day at 2pm") is ParseResult&lt;string&gt;.Success success)
/// {
///     RecurringJob.AddOrUpdate("report", () => SendReport(), success.Value, // "0 14 L * *"
///         new RecurringJobOptions { TimeZone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York") });
/// }
/// </code>
/// </example>
public interface IHangfireCronConverter
{
    /// <summary>
    /// Convert natural language to a Hangfire cron expression
    /// </summary>
    /// <param name="naturalLanguage">Natural language schedule (e.g., "every 30 seconds", "every day at 2pm")</param>
    /// <returns>ParseResult containing the cron expression and any warnings, or an error</returns>
    ParseResult<string> ToHangfireCron(string naturalLanguage);

    /// <summary>
    /// Convert natural language to a Hangfire cron expression, with parser options
    /// </summary>
    /// <param name="naturalLanguage">Natural language schedule</param>
    /// <param name="options">
    /// Parser options. Mode and MinInterval apply. TimeZone is not used, because Hangfire keeps the zone with the job:
    /// put it into <c>RecurringJobOptions.TimeZone</c> instead.
    /// </param>
    /// <returns>ParseResult containing the cron expression and any warnings, or an error</returns>
    ParseResult<string> ToHangfireCron(string naturalLanguage, ScheduleParserOptions options);
}
