using HumanCron.Builders;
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
        /// <returns>Quartz IScheduleBuilder (CronScheduleBuilder or CalendarIntervalScheduleBuilder)</returns>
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
        /// <exception cref="NotSupportedException">Thrown when the schedule pattern cannot be expressed in Quartz.NET</exception>
        public IScheduleBuilder ToQuartzSchedule()
        {
            ArgumentNullException.ThrowIfNull(builder);

            var quartzBuilder = QuartzScheduleBuilder.Create();
            return quartzBuilder.Build(builder.ToSpec());
        }

        /// <summary>
        /// Calculate the appropriate start time for schedules with day-of-week or day-of-month constraints
        /// </summary>
        /// <param name="referenceTime">Optional reference time (defaults to UTC now)</param>
        /// <returns>The calculated start time, or null if no special start time is needed</returns>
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

            var quartzBuilder = QuartzScheduleBuilder.Create();
            return quartzBuilder.CalculateStartTime(builder.ToSpec(), referenceTime);
        }
    }
}
