using Hangfire;
using HumanCron.Builders;
using HumanCron.Models;
using System;
using System.Linq.Expressions;
using System.Threading.Tasks;

namespace HumanCron.Hangfire.Extensions;

/// <summary>
/// Extension methods for ScheduleBuilder to support Hangfire recurring job scheduling
/// </summary>
/// <remarks>
/// The job is saved with the time zone it runs in, and the times are saved as written. The zone is, in order: the one
/// set with InTimeZone, InUtc or InLocalTime, the zone in the options, UTC. The zone of the server is used only after
/// InLocalTime.
///
/// These methods cannot give warnings, such as for months without a 31st. They are always strict and throw when
/// Hangfire cannot run exactly this schedule. For warnings or relaxed mode, convert a phrase with
/// <see cref="IHangfireCronConverter"/>.
/// </remarks>
public static class ScheduleBuilderExtensions
{
    /// <param name="builder">The ScheduleBuilder instance</param>
    extension(ScheduleBuilder builder)
    {
        /// <summary>
        /// Add or update a Hangfire recurring job using the fluent schedule configuration
        /// </summary>
        /// <param name="jobId">The unique job identifier</param>
        /// <param name="methodCall">The method to execute</param>
        /// <param name="options">Optional recurring job options. They are copied, never changed.</param>
        /// <exception cref="InvalidOperationException">
        /// Hangfire cannot run exactly this schedule, or this computer does not know the time zone. The message says why.
        /// </exception>
        /// <example>
        /// <code>
        /// Schedule.Every(30).Seconds()
        ///     .AddOrUpdateHangfireJob("my-job-id", () => DoWork());
        ///
        /// Schedule.Every(1).Day().AtHour(14)
        ///     .InTimeZone(DateTimeZoneProviders.Tzdb["America/New_York"])
        ///     .AddOrUpdateHangfireJob("daily-job", () => DailyTask());
        /// </code>
        /// </example>
        public void AddOrUpdateHangfireJob(
            string jobId,
            Expression<Action> methodCall,
            RecurringJobOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(jobId);
            ArgumentNullException.ThrowIfNull(methodCall);

            var cronExpression = builder.ToHangfireCronExpression();
            RecurringJob.AddOrUpdate(jobId, methodCall, cronExpression, CreateOptions(builder, options));
        }

        /// <summary>
        /// Add or update a Hangfire recurring job using the fluent schedule configuration (generic method)
        /// </summary>
        /// <typeparam name="T">The type containing the method to execute</typeparam>
        /// <param name="jobId">The unique job identifier</param>
        /// <param name="methodCall">The method to execute</param>
        /// <param name="options">Optional recurring job options. They are copied, never changed.</param>
        /// <exception cref="InvalidOperationException">
        /// Hangfire cannot run exactly this schedule, or this computer does not know the time zone. The message says why.
        /// </exception>
        public void AddOrUpdateHangfireJob<T>(
            string jobId,
            Expression<Action<T>> methodCall,
            RecurringJobOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(jobId);
            ArgumentNullException.ThrowIfNull(methodCall);

            var cronExpression = builder.ToHangfireCronExpression();
            RecurringJob.AddOrUpdate(jobId, methodCall, cronExpression, CreateOptions(builder, options));
        }

        /// <summary>
        /// Add or update a Hangfire recurring job using the fluent schedule configuration (async method)
        /// </summary>
        /// <param name="jobId">The unique job identifier</param>
        /// <param name="methodCall">The async method to execute</param>
        /// <param name="options">Optional recurring job options. They are copied, never changed.</param>
        /// <exception cref="InvalidOperationException">
        /// Hangfire cannot run exactly this schedule, or this computer does not know the time zone. The message says why.
        /// </exception>
        public void AddOrUpdateHangfireJob(
            string jobId,
            Expression<Func<Task>> methodCall,
            RecurringJobOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(jobId);
            ArgumentNullException.ThrowIfNull(methodCall);

            var cronExpression = builder.ToHangfireCronExpression();
            RecurringJob.AddOrUpdate(jobId, methodCall, cronExpression, CreateOptions(builder, options));
        }

        /// <summary>
        /// Add or update a Hangfire recurring job using the fluent schedule configuration (generic async method)
        /// </summary>
        /// <typeparam name="T">The type containing the method to execute</typeparam>
        /// <param name="jobId">The unique job identifier</param>
        /// <param name="methodCall">The async method to execute</param>
        /// <param name="options">Optional recurring job options. They are copied, never changed.</param>
        /// <exception cref="InvalidOperationException">
        /// Hangfire cannot run exactly this schedule, or this computer does not know the time zone. The message says why.
        /// </exception>
        public void AddOrUpdateHangfireJob<T>(
            string jobId,
            Expression<Func<T, Task>> methodCall,
            RecurringJobOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(jobId);
            ArgumentNullException.ThrowIfNull(methodCall);

            var cronExpression = builder.ToHangfireCronExpression();
            RecurringJob.AddOrUpdate(jobId, methodCall, cronExpression, CreateOptions(builder, options));
        }

        /// <summary>
        /// Convert the fluent schedule to a Hangfire cron expression
        /// </summary>
        /// <remarks>
        /// The expression does not contain the time zone. When you pass it to Hangfire yourself, put the zone into
        /// <c>RecurringJobOptions.TimeZone</c>.
        /// </remarks>
        /// <returns>A cron expression with 5 fields, or 6 when the schedule uses seconds</returns>
        /// <exception cref="InvalidOperationException">Hangfire cannot run exactly this schedule. The message says why.</exception>
        /// <example>
        /// <code>
        /// Schedule.Every(15).Minutes().ToHangfireCronExpression(); // "*/15 * * * *"
        /// Schedule.Every(30).Seconds().ToHangfireCronExpression(); // "*/30 * * * * *"
        /// </code>
        /// </example>
        public string ToHangfireCronExpression()
        {
            ArgumentNullException.ThrowIfNull(builder);

            return HangfireCronConverter.Create().ToHangfireCron(builder.ToSpec()) switch
            {
                ParseResult<string>.Success success => success.Value,
                ParseResult<string>.Error error => throw new InvalidOperationException(
                    $"Failed to convert schedule to Hangfire cron: {error.Message}", error.Exception),
                var result => throw new InvalidOperationException($"Unknown result type: {result.GetType().Name}")
            };
        }
    }

    private static RecurringJobOptions CreateOptions(ScheduleBuilder builder, RecurringJobOptions? options) =>
        HangfireJobOptions.Create(options, builder.ExplicitTimeZone) switch
        {
            ParseResult<RecurringJobOptions>.Success success => success.Value,
            ParseResult<RecurringJobOptions>.Error error => throw new InvalidOperationException(error.Message, error.Exception),
            var result => throw new InvalidOperationException($"Unknown result type: {result.GetType().Name}")
        };
}
