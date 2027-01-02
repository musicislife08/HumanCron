using HumanCron.Models;
using HumanCron.Parsing;
using NodaTime;

namespace HumanCron.Hangfire;

/// <summary>
/// Converts between natural language and cron expressions for Hangfire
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

    /// <summary>
    /// Say when a Hangfire cron expression runs, in the time zone that is stored with the job
    /// </summary>
    /// <param name="cronExpression">Hangfire cron expression with 5 fields, or 6 with seconds first, or a nickname such as "@daily"</param>
    /// <returns>
    /// A phrase that runs at exactly the same times. When there is none, an Error with the reason NotSupportedByTarget, whose message
    /// says in plain words when it runs. Text that is not valid is an Error with the reason NotUnderstood.
    /// </returns>
    ParseResult<string> ToNaturalLanguage(string cronExpression);

    /// <summary>
    /// Say when a Hangfire cron expression runs, in the time of whoever reads it
    /// </summary>
    /// <param name="cronExpression">Hangfire cron expression with 5 fields, or 6 with seconds first, or a nickname such as "@daily"</param>
    /// <param name="jobTimeZone">
    /// The zone that is stored with the job, from <c>RecurringJobOptions.TimeZone</c>. It is UTC for jobs that were saved without one.
    /// </param>
    /// <param name="readerTimeZone">The reader's time zone. Hours and days both move.</param>
    /// <returns>
    /// A phrase in the reader's time, with a ClockChange warning when the difference between the two zones changes during the year. An Error when
    /// no phrase says it exactly in the reader's time.
    /// </returns>
    ParseResult<string> ToNaturalLanguage(string cronExpression, DateTimeZone jobTimeZone, DateTimeZone readerTimeZone);
}
