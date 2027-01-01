using HumanCron.Builders;
using HumanCron.Models;
using NodaTime;
using Quartz;
using System;

namespace HumanCron.Quartz.Extensions;

/// <summary>
/// Extension methods for ScheduleBuilder to support Quartz.NET schedule generation
/// </summary>
public static class ScheduleBuilderExtensions
{
    /// <param name="builder">The ScheduleBuilder instance</param>
    extension(ScheduleBuilder builder)
    {
        /// <summary>
        /// Build a Quartz.NET IScheduleBuilder from the fluent schedule configuration
        /// </summary>
        /// <returns>Quartz IScheduleBuilder (cron, recurrence or calendar interval)</returns>
        /// <example>
        /// <code>
        /// var quartzSchedule = new ScheduleBuilder()
        ///     .Every(1).Day()
        ///     .At(14, 0)
        ///     .ToQuartzSchedule();
        /// 
        /// var trigger = TriggerBuilder.Create()
        ///     .WithSchedule(quartzSchedule)
        ///     .Build();
        /// </code>
        /// </example>
        /// <exception cref="NotSupportedException">Quartz cannot run exactly this schedule. The message says why.</exception>
        public IScheduleBuilder ToQuartzSchedule()
        {
            ArgumentNullException.ThrowIfNull(builder);

            return CreatePlan(builder, SystemClock.Instance).Schedule;
        }

        /// <summary>
        /// Calculate when the trigger must start. Schedules such as every 2 weeks on Sunday count from there.
        /// </summary>
        /// <param name="referenceTime">Optional reference time (defaults to UTC now)</param>
        /// <returns>The calculated start time, or null if no special start time is needed</returns>
        /// <exception cref="NotSupportedException">Quartz cannot run exactly this schedule. The message says why.</exception>
        /// <example>
        /// <code>
        /// var schedule = new ScheduleBuilder()
        ///     .Every(2).Weeks()
        ///     .On(DayOfWeek.Sunday)
        ///     .At(14, 0);
        /// 
        /// var quartzSchedule = schedule.ToQuartzSchedule();
        /// var startTime = schedule.CalculateQuartzStartTime();
        /// 
        /// var trigger = TriggerBuilder.Create()
        ///     .WithSchedule(quartzSchedule)
        ///     .StartAt(startTime ?? DateTimeOffset.UtcNow)
        ///     .Build();
        /// </code>
        /// </example>
        public DateTimeOffset? CalculateQuartzStartTime(DateTimeOffset? referenceTime = null)
        {
            ArgumentNullException.ThrowIfNull(builder);

            return CreatePlan(builder, referenceTime is { } time ? new FixedClock(Instant.FromDateTimeOffset(time)) : SystemClock.Instance).StartAt;
        }
    }

    private static QuartzSchedulePlan CreatePlan(ScheduleBuilder builder, IClock clock) =>
        new QuartzScheduleBuilder(clock).Build(builder.ToSpec()) switch
        {
            ParseResult<QuartzSchedulePlan>.Success(var plan) => plan,
            ParseResult<QuartzSchedulePlan>.Error error => throw new NotSupportedException(error.Message),
            var result => throw new InvalidOperationException($"Unknown result: {result.GetType().Name}")
        };
}
