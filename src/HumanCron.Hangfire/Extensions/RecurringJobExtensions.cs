using Hangfire;
using HumanCron.Models;
using NodaTime;
using System;
using System.Linq.Expressions;
using System.Threading.Tasks;

namespace HumanCron.Hangfire.Extensions;

/// <summary>
/// Methods that add a Hangfire recurring job with a natural language schedule
/// </summary>
/// <remarks>
/// Example: <c>RecurringJobExtensions.AddOrUpdate("job-id", "every day at 2pm", () => DoWork(), userTimeZone)</c>
///
/// The job is saved with the time zone it runs in, and the times are saved as written. The zone is, in order:
/// userTimeZone, the zone in the options, UTC. It is never the zone of the server.
///
/// These methods return nothing, so they cannot give warnings, such as for months without a 31st. They are always
/// strict and throw when Hangfire cannot run exactly what the text says. For warnings, relaxed mode or a minimum
/// interval, convert the text with <see cref="IHangfireCronConverter"/> and pass the result to Hangfire's own
/// RecurringJob.AddOrUpdate.
/// </remarks>
public static class RecurringJobExtensions
{
    /// <summary>
    /// Add or update a recurring job using natural language schedule
    /// </summary>
    /// <param name="jobId">The unique job identifier</param>
    /// <param name="naturalLanguageSchedule">Natural language schedule (e.g., "every 30 seconds", "every day at 2pm")</param>
    /// <param name="methodCall">The method to execute</param>
    /// <param name="userTimeZone">The zone the times are meant in. Null uses the zone in the options, or UTC without options.</param>
    /// <param name="options">Optional recurring job options. They are copied, never changed.</param>
    /// <exception cref="ArgumentException">
    /// Hangfire cannot run exactly this schedule, or this computer does not know the time zone. The message says why.
    /// </exception>
    public static void AddOrUpdate(
        string jobId,
        string naturalLanguageSchedule,
        Expression<Action> methodCall,
        DateTimeZone? userTimeZone = null,
        RecurringJobOptions? options = null)
    {
        var cronExpression = ConvertToCron(naturalLanguageSchedule);
        RecurringJob.AddOrUpdate(jobId, methodCall, cronExpression, CreateOptions(options, userTimeZone));
    }

    /// <summary>
    /// Add or update a recurring job using natural language schedule with generic method call
    /// </summary>
    /// <typeparam name="T">The type containing the method to execute</typeparam>
    /// <param name="jobId">The unique job identifier</param>
    /// <param name="naturalLanguageSchedule">Natural language schedule (e.g., "every 30 seconds", "every day at 2pm")</param>
    /// <param name="methodCall">The method to execute</param>
    /// <param name="userTimeZone">The zone the times are meant in. Null uses the zone in the options, or UTC without options.</param>
    /// <param name="options">Optional recurring job options. They are copied, never changed.</param>
    /// <exception cref="ArgumentException">
    /// Hangfire cannot run exactly this schedule, or this computer does not know the time zone. The message says why.
    /// </exception>
    public static void AddOrUpdate<T>(
        string jobId,
        string naturalLanguageSchedule,
        Expression<Action<T>> methodCall,
        DateTimeZone? userTimeZone = null,
        RecurringJobOptions? options = null)
    {
        var cronExpression = ConvertToCron(naturalLanguageSchedule);
        RecurringJob.AddOrUpdate(jobId, methodCall, cronExpression, CreateOptions(options, userTimeZone));
    }

    /// <summary>
    /// Add or update a recurring job using natural language schedule with Func method call
    /// </summary>
    /// <param name="jobId">The unique job identifier</param>
    /// <param name="naturalLanguageSchedule">Natural language schedule (e.g., "every 30 seconds", "every day at 2pm")</param>
    /// <param name="methodCall">The method to execute</param>
    /// <param name="userTimeZone">The zone the times are meant in. Null uses the zone in the options, or UTC without options.</param>
    /// <param name="options">Optional recurring job options. They are copied, never changed.</param>
    /// <exception cref="ArgumentException">
    /// Hangfire cannot run exactly this schedule, or this computer does not know the time zone. The message says why.
    /// </exception>
    public static void AddOrUpdate(
        string jobId,
        string naturalLanguageSchedule,
        Expression<Func<Task>> methodCall,
        DateTimeZone? userTimeZone = null,
        RecurringJobOptions? options = null)
    {
        var cronExpression = ConvertToCron(naturalLanguageSchedule);
        RecurringJob.AddOrUpdate(jobId, methodCall, cronExpression, CreateOptions(options, userTimeZone));
    }

    /// <summary>
    /// Add or update a recurring job using natural language schedule with generic Func method call
    /// </summary>
    /// <typeparam name="T">The type containing the method to execute</typeparam>
    /// <param name="jobId">The unique job identifier</param>
    /// <param name="naturalLanguageSchedule">Natural language schedule (e.g., "every 30 seconds", "every day at 2pm")</param>
    /// <param name="methodCall">The method to execute</param>
    /// <param name="userTimeZone">The zone the times are meant in. Null uses the zone in the options, or UTC without options.</param>
    /// <param name="options">Optional recurring job options. They are copied, never changed.</param>
    /// <exception cref="ArgumentException">
    /// Hangfire cannot run exactly this schedule, or this computer does not know the time zone. The message says why.
    /// </exception>
    public static void AddOrUpdate<T>(
        string jobId,
        string naturalLanguageSchedule,
        Expression<Func<T, Task>> methodCall,
        DateTimeZone? userTimeZone = null,
        RecurringJobOptions? options = null)
    {
        var cronExpression = ConvertToCron(naturalLanguageSchedule);
        RecurringJob.AddOrUpdate(jobId, methodCall, cronExpression, CreateOptions(options, userTimeZone));
    }

    private static string ConvertToCron(string naturalLanguageSchedule) =>
        HangfireCronConverter.Create().ToHangfireCron(naturalLanguageSchedule) switch
        {
            ParseResult<string>.Success success => success.Value,
            ParseResult<string>.Error error => throw new ArgumentException(
                $"Failed to parse natural language schedule: {error.Message}", nameof(naturalLanguageSchedule), error.Exception),
            var result => throw new InvalidOperationException($"Unknown result type: {result.GetType().Name}")
        };

    private static RecurringJobOptions CreateOptions(RecurringJobOptions? options, DateTimeZone? userTimeZone) =>
        HangfireJobOptions.Create(options, userTimeZone) switch
        {
            ParseResult<RecurringJobOptions>.Success success => success.Value,
            ParseResult<RecurringJobOptions>.Error error => throw new ArgumentException(error.Message, nameof(userTimeZone), error.Exception),
            var result => throw new InvalidOperationException($"Unknown result type: {result.GetType().Name}")
        };
}
