using HumanCron.Models;
using HumanCron.Abstractions;
using HumanCron.Converters.Duration;
using HumanCron.Cron;
using HumanCron.Quartz.Abstractions;
using HumanCron.Quartz.Helpers;
using Quartz;
using System;
using NodaTime;
// ReSharper disable MemberCanBePrivate.Global

namespace HumanCron.Quartz.Converters;

/// <summary>
/// Converts between natural language and Quartz.NET schedules
/// Provides bidirectional conversion: natural language ↔ Quartz IScheduleBuilder
/// </summary>
public sealed class QuartzScheduleConverter : IQuartzScheduleConverter
{
    private readonly PhraseTranslator<QuartzSchedulePlan> _translator;
    private readonly QuartzExplainer _explainer;
    private readonly DateTimeZone _localTimeZone;
    private readonly IHumanDurationConverter _durationConverter;

    /// <summary>
    /// Internal constructor for dependency injection (tests only)
    /// </summary>
    /// <param name="parser">Natural language parser</param>
    /// <param name="clock">Clock for date/time operations (SystemClock.Instance in production, FakeClock in tests)</param>
    /// <param name="localTimeZone">Server's local timezone (GetSystemDefault() in production, explicit timezone in tests)</param>
    internal QuartzScheduleConverter(IScheduleParser parser, IClock clock, DateTimeZone localTimeZone)
    {
        ArgumentNullException.ThrowIfNull(parser);
        _localTimeZone = localTimeZone ?? throw new ArgumentNullException(nameof(localTimeZone));
        _translator = new QuartzScheduleBuilder(clock).CreateTranslator(parser);
        _explainer = new QuartzExplainer(clock);
        _durationConverter = new HumanDurationConverter(clock);
    }

    public ParseResult<IScheduleBuilder> ToQuartzSchedule(
        string naturalLanguage,
        CronTriggerMisfireInstruction misfireInstruction = CronTriggerMisfireInstruction.SmartPolicy)
    {
        return ToQuartzSchedule(naturalLanguage, (DateTimeZone?)null, misfireInstruction);
    }

    /// <summary>
    /// Convert natural language to Quartz.NET schedule with timezone support (internal for testing)
    /// </summary>
    /// <param name="naturalLanguage">Natural language schedule (e.g., "every day at 2pm")</param>
    /// <param name="userTimezone">
    /// User's timezone for interpreting times (null = use system default timezone)
    /// Quartz stores timezone metadata, so DST changes are handled automatically
    /// Use IANA timezone IDs (e.g., DateTimeZoneProviders.Tzdb["America/New_York"])
    /// </param>
    /// <param name="misfireInstruction">
    /// Misfire policy (default: SmartPolicy), applied to whichever recurring trigger family results
    /// </param>
    /// <returns>ParseResult containing Quartz IScheduleBuilder or error</returns>
    /// <remarks>
    /// Unlike Unix cron, Quartz schedules preserve timezone information via .InTimeZone().
    /// This means DST transitions are handled automatically at runtime.
    ///
    /// Examples:
    /// - Default: ToQuartzSchedule("every day at 2pm") → 2pm in system timezone
    /// - Explicit: ToQuartzSchedule("every day at 2pm", newYork) → 2pm in New York, also after clock changes.
    ///   Callers outside of HumanCron set ScheduleParserOptions.TimeZone instead.
    /// </remarks>
    internal ParseResult<IScheduleBuilder> ToQuartzSchedule(
        string naturalLanguage,
        DateTimeZone? userTimezone,
        CronTriggerMisfireInstruction misfireInstruction = CronTriggerMisfireInstruction.SmartPolicy)
    {
        return ToQuartzSchedule(
            naturalLanguage,
            new Parsing.ScheduleParserOptions { TimeZone = userTimezone ?? _localTimeZone },
            misfireInstruction);
    }

    /// <inheritdoc/>
    public ParseResult<IScheduleBuilder> ToQuartzSchedule(
        string naturalLanguage,
        Parsing.ScheduleParserOptions options,
        CronTriggerMisfireInstruction misfireInstruction = CronTriggerMisfireInstruction.SmartPolicy)
    {
        var planResult = CreatePlan(naturalLanguage, options, misfireInstruction);
        if (planResult is not ParseResult<QuartzSchedulePlan>.Success success)
        {
            var error = (ParseResult<QuartzSchedulePlan>.Error)planResult;
            return new ParseResult<IScheduleBuilder>.Error(error.Message, error.Reason, error.Exception);
        }

        return new ParseResult<IScheduleBuilder>.Success(success.Value.Schedule)
        {
            Warnings = success.Value.StartAt is { } startAt
                ? [.. success.Warnings, StartTimeWarning(startAt, options.TimeZone)]
                : success.Warnings
        };
    }

    private ParseResult<QuartzSchedulePlan> CreatePlan(
        string naturalLanguage, Parsing.ScheduleParserOptions options, CronTriggerMisfireInstruction misfireInstruction)
    {
        var result = _translator.Translate(naturalLanguage, options);
        return result is ParseResult<QuartzSchedulePlan>.Success success
            ? success with
            {
                Value = success.Value with
                {
                    Schedule = MisfireInstructionHelper.ApplyMisfireInstruction(success.Value.Schedule, misfireInstruction)
                }
            }
            : result;
    }

    /// <summary>
    /// A schedule cannot hold the start time it counts from. Only the trigger can.
    /// </summary>
    private static ParseWarning StartTimeWarning(DateTimeOffset startAt, DateTimeZone timeZone)
    {
        return new ParseWarning(
            ParseWarningKind.StartTimeRequired,
            $"This schedule starts counting on {MomentText.Write(Instant.FromDateTimeOffset(startAt), timeZone)}, and it cannot hold that start time itself. " +
            "Without that start time it can run on other dates, or fail. CreateTriggerBuilder creates a trigger that starts then. Otherwise, set the start time of your trigger.");
    }

    /// <inheritdoc/>
    public ParseResult<string> ToNaturalLanguage(IScheduleBuilder? scheduleBuilder) => scheduleBuilder is null
        ? new ParseResult<string>.Error("Schedule builder cannot be null", ParseErrorReason.NotUnderstood)
        : _explainer.Explain(scheduleBuilder);

    /// <inheritdoc/>
    public ParseResult<string> ToNaturalLanguage(ITrigger trigger, DateTimeZone? readerTimeZone = null) => trigger is null
        ? new ParseResult<string>.Error("Trigger cannot be null", ParseErrorReason.NotUnderstood)
        : _explainer.Explain(trigger, readerTimeZone);

    public ParseResult<TriggerBuilder<IJob>> CreateTriggerBuilder(
        string naturalLanguage,
        CronTriggerMisfireInstruction misfireInstruction = CronTriggerMisfireInstruction.SmartPolicy)
    {
        return CreateTriggerBuilder(
            naturalLanguage,
            new Parsing.ScheduleParserOptions { TimeZone = _localTimeZone },
            misfireInstruction);
    }

    /// <inheritdoc/>
    public ParseResult<TriggerBuilder<IJob>> CreateTriggerBuilder(
        string naturalLanguage,
        Parsing.ScheduleParserOptions options,
        CronTriggerMisfireInstruction misfireInstruction = CronTriggerMisfireInstruction.SmartPolicy)
    {
        var planResult = CreatePlan(naturalLanguage, options, misfireInstruction);
        if (planResult is not ParseResult<QuartzSchedulePlan>.Success success)
        {
            var error = (ParseResult<QuartzSchedulePlan>.Error)planResult;
            return new ParseResult<TriggerBuilder<IJob>>.Error(error.Message, error.Reason, error.Exception);
        }

        var triggerBuilder = TriggerBuilder.Create().WithSchedule(success.Value.Schedule);
        if (success.Value.StartAt is { } startAt)
        {
            triggerBuilder.StartAt(startAt);
        }

        return new ParseResult<TriggerBuilder<IJob>>.Success(triggerBuilder) { Warnings = success.Warnings };
    }

    /// <inheritdoc/>
    public ParseResult<TriggerBuilder<IJob>> CreateOneTimeTriggerBuilder(
        string duration,
        DateTimeOffset? anchor = null,
        DateTimeZone? timeZone = null,
        SimpleTriggerMisfireInstruction misfireInstruction = SimpleTriggerMisfireInstruction.SmartPolicy)
    {
        var futureTimeResult = _durationConverter.ToFutureTime(duration, anchor, timeZone);
        if (futureTimeResult is not ParseResult<DateTimeOffset>.Success success)
        {
            var error = (ParseResult<DateTimeOffset>.Error)futureTimeResult;
            return new ParseResult<TriggerBuilder<IJob>>.Error(error.Message, error.Reason, error.Exception);
        }

        var scheduleBuilder = MisfireInstructionHelper.ApplyMisfireInstruction(
            SimpleScheduleBuilder.Create().WithRepeatCount(0),
            misfireInstruction);

        var triggerBuilder = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartAt(success.Value.ToUniversalTime());

        return new ParseResult<TriggerBuilder<IJob>>.Success(triggerBuilder) { Warnings = success.Warnings };
    }
}
