using HumanCron.Models;
using HumanCron.Parsing;
using NodaTime;
using Quartz;
using System;

namespace HumanCron.Quartz.Abstractions;

/// <summary>
/// Bidirectional converter between natural language and Quartz.NET schedule builders
/// </summary>
/// <remarks>
/// Uses the first kind of Quartz schedule that runs exactly when the phrase says, or returns an error:
///
/// 1. Cron (<see cref="CronScheduleBuilder"/>): "every day at 2pm", "every month on last friday"
/// 2. A recurrence rule (<see cref="RecurrenceScheduleBuilder"/>) for days, weeks, months and years that cron cannot
///    count: "every 2 weeks on sunday at 3am". It keeps the local time when the clocks change.
/// 3. A calendar interval (<see cref="CalendarIntervalScheduleBuilder"/>) for uneven seconds, minutes and hours:
///    "every 45 minutes". It counts real time.
///
/// The last two count from the start of the trigger. When the phrase names a day or a time, the trigger must start at
/// the next time that fits, which only <see cref="CreateTriggerBuilder(string, CronTriggerMisfireInstruction)"/> can set.
/// An app that creates its triggers again restarts the count.
///
/// Misfire instructions: recurring schedules take a <see cref="CronTriggerMisfireInstruction"/>.
/// The caller cannot know which kind of trigger a phrase yields, and the three families share the same four
/// policies with identical names and values, so the value is applied to whichever results. One-time triggers
/// always build a simple trigger and take <see cref="SimpleTriggerMisfireInstruction"/> directly.
/// </remarks>
public interface IQuartzScheduleConverter
{
    /// <summary>
    /// Convert natural language to Quartz schedule builder
    /// </summary>
    /// <remarks>
    /// A schedule cannot hold a start time. When it needs one, the result has a
    /// <see cref="ParseWarningKind.StartTimeRequired"/> warning. Use CreateTriggerBuilder to have it set.
    /// </remarks>
    /// <param name="naturalLanguage">Natural language schedule (e.g., "every 2 weeks on sunday at 3am")</param>
    /// <param name="misfireInstruction">
    /// Misfire policy (default: SmartPolicy). Applied to whichever recurring trigger family results.
    /// </param>
    /// <returns>ParseResult with IScheduleBuilder, or an Error when Quartz cannot run exactly this</returns>
    /// <example>
    /// <code>
    /// // Cron schedules such as this one need no start time
    /// var result = converter.ToQuartzSchedule("every day at 2pm", CronTriggerMisfireInstruction.DoNothing);
    /// if (result is ParseResult&lt;IScheduleBuilder&gt;.Success success)
    /// {
    ///     if (success.Warnings.Any(warning => warning.Kind == ParseWarningKind.StartTimeRequired))
    ///     {
    ///         // "every 2 weeks on friday": use CreateTriggerBuilder, or set the start time yourself.
    ///         // Without it, the trigger can run on other dates, or Quartz fails to schedule it.
    ///     }
    ///
    ///     var trigger = TriggerBuilder.Create()
    ///         .WithSchedule(success.Value)
    ///         .Build();
    /// }
    /// </code>
    /// </example>
    ParseResult<IScheduleBuilder> ToQuartzSchedule(
        string naturalLanguage,
        CronTriggerMisfireInstruction misfireInstruction = CronTriggerMisfireInstruction.SmartPolicy);

    /// <summary>
    /// Convert natural language to Quartz schedule builder, with full parser options
    /// (timezone and/or a MinInterval floor)
    /// </summary>
    /// <param name="naturalLanguage">Natural language schedule (e.g., "every 2 weeks on sunday at 3am")</param>
    /// <param name="options">
    /// Parser options. Unlike the misfire-only overload, options.TimeZone is used exactly
    /// as given (default = system timezone) - there is no per-converter local-timezone
    /// fallback once you pass this object yourself, matching System.Text.Json's
    /// JsonSerializerOptions.
    /// </param>
    /// <param name="misfireInstruction">
    /// Misfire policy (default: SmartPolicy). Applied to whichever recurring trigger family results.
    /// </param>
    /// <returns>ParseResult with IScheduleBuilder, or an Error if MinInterval is set and violated</returns>
    /// <example>
    /// <code>
    /// var options = new ScheduleParserOptions { MinInterval = TimeSpan.FromMinutes(15) };
    /// var result = converter.ToQuartzSchedule("every 5 minutes", options); // Error: runs more often than 15 minutes
    ///
    /// // Cron schedules such as this one need no start time
    /// if (converter.ToQuartzSchedule("every day at 2pm", options) is ParseResult&lt;IScheduleBuilder&gt;.Success success)
    /// {
    ///     var trigger = TriggerBuilder.Create()
    ///         .WithSchedule(success.Value)
    ///         .Build();
    /// }
    /// </code>
    /// </example>
    ParseResult<IScheduleBuilder> ToQuartzSchedule(
        string naturalLanguage,
        ScheduleParserOptions options,
        CronTriggerMisfireInstruction misfireInstruction = CronTriggerMisfireInstruction.SmartPolicy);

    /// <summary>
    /// Say when a Quartz schedule runs, in its own time zone
    /// </summary>
    /// <remarks>
    /// A schedule does not know when it starts. For one that counts from its start, such as every 2 weeks, the phrase does not say in which
    /// weeks it runs. <see cref="ToNaturalLanguage(ITrigger, DateTimeZone)"/> also names the next run.
    /// </remarks>
    /// <param name="scheduleBuilder">A cron, recurrence or calendar interval schedule</param>
    /// <returns>
    /// A phrase that runs at exactly the same times. When there is none, an Error with the reason NotSupportedByTarget, whose message
    /// says what the schedule does.
    /// </returns>
    /// <example>
    /// <code>
    /// var builder = CronScheduleBuilder.Create("0 0 14 * * ?");
    /// var result = converter.ToNaturalLanguage(builder);
    /// if (result is ParseResult&lt;string&gt;.Success success)
    /// {
    ///     Console.WriteLine(success.Value); // "every day at 2pm"
    /// }
    /// </code>
    /// </example>
    ParseResult<string> ToNaturalLanguage(IScheduleBuilder? scheduleBuilder);

    /// <summary>
    /// Say when a Quartz trigger runs
    /// </summary>
    /// <param name="trigger">A trigger with a cron schedule, a recurrence rule or a calendar interval</param>
    /// <param name="readerTimeZone">The time zone of whoever reads the phrase (null = the time zone of the trigger). Hours and days both move.</param>
    /// <returns>
    /// A phrase that runs at exactly the same times. Its warnings have what the phrase cannot say:
    /// <see cref="ParseWarningKind.StartTimeRequired"/> when the trigger starts later or counts from its start, with the next run, and
    /// <see cref="ParseWarningKind.ClockChange"/> when the times move for the reader during the year.
    /// An Error with the reason NotSupportedByTarget when no phrase says it, and for triggers with an end time or a calendar. The message says
    /// what the trigger does.
    /// </returns>
    /// <example>
    /// <code>
    /// var trigger = await scheduler.GetTrigger(new TriggerKey("report"));
    /// if (trigger is not null &amp;&amp; converter.ToNaturalLanguage(trigger, userTimeZone) is ParseResult&lt;string&gt;.Success success)
    /// {
    ///     Console.WriteLine(success.Value); // "every 2 weeks on friday at 5pm"
    /// }
    /// </code>
    /// </example>
    ParseResult<string> ToNaturalLanguage(ITrigger trigger, DateTimeZone? readerTimeZone = null);

    /// <summary>
    /// Create a pre-configured TriggerBuilder with schedule, start time, and misfire handling already set
    /// The start time is the next time that fits the phrase, for schedules that count from there
    /// </summary>
    /// <param name="naturalLanguage">Natural language schedule (e.g., "every 3 weeks on sunday at 2pm")</param>
    /// <param name="misfireInstruction">
    /// Misfire policy (default: SmartPolicy). Applied to whichever recurring trigger family results.
    /// </param>
    /// <returns>ParseResult with TriggerBuilder ready for job-specific configuration</returns>
    /// <example>
    /// <code>
    /// // Use default misfire handling (SmartPolicy)
    /// var result = converter.CreateTriggerBuilder("every 3 weeks on sunday at 2pm");
    ///
    /// // Skip missed executions
    /// var result = converter.CreateTriggerBuilder("every day at 2pm", CronTriggerMisfireInstruction.DoNothing);
    ///
    /// // Fire all missed runs
    /// var result = converter.CreateTriggerBuilder("every hour", CronTriggerMisfireInstruction.IgnoreMisfires);
    ///
    /// if (result is ParseResult&lt;TriggerBuilder&lt;IJob&gt;&gt;.Success success)
    /// {
    ///     var trigger = success.Value
    ///         .WithIdentity("myTrigger", "myGroup")
    ///         .ForJob("myJob", "myJobGroup")
    ///         .Build();
    /// }
    /// </code>
    /// </example>
    ParseResult<TriggerBuilder<IJob>> CreateTriggerBuilder(
        string naturalLanguage,
        CronTriggerMisfireInstruction misfireInstruction = CronTriggerMisfireInstruction.SmartPolicy);

    /// <summary>
    /// Create a pre-configured TriggerBuilder, with full parser options
    /// (timezone and/or a MinInterval floor)
    /// </summary>
    /// <param name="naturalLanguage">Natural language schedule (e.g., "every 3 weeks on sunday at 2pm")</param>
    /// <param name="options">
    /// Parser options. Unlike the misfire-only overload, options.TimeZone is used exactly
    /// as given (default = system timezone) - there is no per-converter local-timezone
    /// fallback once you pass this object yourself, matching System.Text.Json's
    /// JsonSerializerOptions.
    /// </param>
    /// <param name="misfireInstruction">
    /// Misfire policy (default: SmartPolicy). Applied to whichever recurring trigger family results.
    /// </param>
    /// <returns>ParseResult with TriggerBuilder, or an Error if MinInterval is set and violated</returns>
    /// <example>
    /// <code>
    /// var options = new ScheduleParserOptions { MinInterval = TimeSpan.FromMinutes(15) };
    /// var result = converter.CreateTriggerBuilder("every day at 2pm", options);
    ///
    /// if (result is ParseResult&lt;TriggerBuilder&lt;IJob&gt;&gt;.Success success)
    /// {
    ///     var trigger = success.Value
    ///         .WithIdentity("myTrigger", "myGroup")
    ///         .ForJob("myJob", "myJobGroup")
    ///         .Build();
    /// }
    /// </code>
    /// </example>
    ParseResult<TriggerBuilder<IJob>> CreateTriggerBuilder(
        string naturalLanguage,
        ScheduleParserOptions options,
        CronTriggerMisfireInstruction misfireInstruction = CronTriggerMisfireInstruction.SmartPolicy);

    /// <summary>
    /// Create a pre-configured one-time TriggerBuilder for a relative duration from an anchor
    /// No repeating schedule - fires exactly once at anchor + duration
    /// </summary>
    /// <param name="duration">Natural language duration (e.g., "2 hours", "1d 2h 30m")</param>
    /// <param name="anchor">Optional anchor instant (null = now)</param>
    /// <param name="timeZone">
    /// Optional timezone for DST-aware calendar (month/year) math (null = naive/offset-preserving,
    /// see HumanCron.Abstractions.IHumanDurationConverter.ToFutureTime)
    /// </param>
    /// <param name="misfireInstruction">
    /// Simple-trigger misfire policy (default: SmartPolicy). One-time triggers are always simple triggers.
    /// </param>
    /// <returns>ParseResult with TriggerBuilder pre-configured with StartAt and no repeating schedule</returns>
    /// <example>
    /// <code>
    /// // Schedule a one-time job 2 hours from now
    /// var result = converter.CreateOneTimeTriggerBuilder("2 hours");
    /// if (result is ParseResult&lt;TriggerBuilder&lt;IJob&gt;&gt;.Success success)
    /// {
    ///     var trigger = success.Value
    ///         .WithIdentity("unfreezeTrigger", "myGroup")
    ///         .ForJob("unfreezeJob", "myJobGroup")
    ///         .Build();
    /// }
    /// </code>
    /// </example>
    ParseResult<TriggerBuilder<IJob>> CreateOneTimeTriggerBuilder(
        string duration,
        DateTimeOffset? anchor = null,
        DateTimeZone? timeZone = null,
        SimpleTriggerMisfireInstruction misfireInstruction = SimpleTriggerMisfireInstruction.SmartPolicy);
}
