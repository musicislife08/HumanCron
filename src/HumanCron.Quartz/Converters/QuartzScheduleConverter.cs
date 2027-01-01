using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Abstractions;
using HumanCron.Converters.Duration;
using HumanCron.Cron;
using HumanCron.Quartz.Abstractions;
using HumanCron.Quartz.Helpers;
using HumanCron.Utilities;
using Quartz;
using System;
using System.Globalization;
using NodaTime;
// ReSharper disable MemberCanBePrivate.Global

namespace HumanCron.Quartz.Converters;

/// <summary>
/// Converts between natural language and Quartz.NET schedules
/// Provides bidirectional conversion: natural language ↔ Quartz IScheduleBuilder
/// </summary>
public sealed class QuartzScheduleConverter : IQuartzScheduleConverter
{
    private readonly IScheduleFormatter _formatter;
    private readonly PhraseTranslator<QuartzSchedulePlan> _translator;
    private readonly QuartzScheduleParser _quartzParser;
    private readonly DateTimeZone _localTimeZone;
    private readonly IHumanDurationConverter _durationConverter;

    /// <summary>
    /// Internal constructor for dependency injection (tests only)
    /// </summary>
    /// <param name="parser">Natural language parser</param>
    /// <param name="formatter">Natural language formatter</param>
    /// <param name="clock">Clock for date/time operations (SystemClock.Instance in production, FakeClock in tests)</param>
    /// <param name="localTimeZone">Server's local timezone (GetSystemDefault() in production, explicit timezone in tests)</param>
    internal QuartzScheduleConverter(IScheduleParser parser, IScheduleFormatter formatter, IClock clock, DateTimeZone localTimeZone)
    {
        ArgumentNullException.ThrowIfNull(parser);
        _formatter = formatter ?? throw new ArgumentNullException(nameof(formatter));
        _localTimeZone = localTimeZone ?? throw new ArgumentNullException(nameof(localTimeZone));
        _translator = new QuartzScheduleBuilder(clock).CreateTranslator(parser);
        _quartzParser = new QuartzScheduleParser();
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
    /// <param name="naturalLanguage">Natural language schedule (e.g., "1d at 2pm")</param>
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
    /// - Default: ToQuartzSchedule("1d at 2pm") → 2pm in system timezone
    /// - Explicit: ToQuartzSchedule("1d at 2pm", EST) → 2pm EST (handles DST automatically)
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
        var start = Instant.FromDateTimeOffset(startAt).InZone(timeZone);
        return new ParseWarning(
            ParseWarningKind.StartTimeRequired,
            $"This schedule starts counting on {start.Date.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture)} at " +
            $"{PhraseText.Time(start.TimeOfDay.ToTimeOnly())} ({timeZone.Id}), and it cannot hold that start time itself. " +
            "Without that start time it can run on other dates, or fail. CreateTriggerBuilder creates a trigger that starts then. Otherwise, set the start time of your trigger.");
    }

    public ParseResult<string> ToNaturalLanguage(IScheduleBuilder? scheduleBuilder)
    {
        if (scheduleBuilder == null)
        {
            return new ParseResult<string>.Error("Schedule builder cannot be null", ParseErrorReason.NotUnderstood);
        }

        // Step 1: Parse Quartz schedule to ScheduleSpec
        var parseResult = _quartzParser.ParseScheduleBuilder(scheduleBuilder);
        if (parseResult is not ParseResult<ScheduleSpec>.Success success)
        {
            var error = (ParseResult<ScheduleSpec>.Error)parseResult;
            return new ParseResult<string>.Error(error.Message, error.Reason);
        }

        var spec = success.Value;

        // Step 2: Format ScheduleSpec to natural language
        var naturalLanguage = _formatter.Format(spec);
        return new ParseResult<string>.Success(naturalLanguage) { Warnings = success.Warnings };
    }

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
