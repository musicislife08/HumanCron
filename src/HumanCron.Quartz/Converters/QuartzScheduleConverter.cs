using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Abstractions;
using HumanCron.Converters.Duration;
using HumanCron.Quartz.Abstractions;
using HumanCron.Quartz.Helpers;
using HumanCron.Utilities;
using Quartz;
using System;
using System.Linq;
using NodaTime;
using IntervalUnit = HumanCron.Models.Internal.IntervalUnit;
// ReSharper disable MemberCanBePrivate.Global

namespace HumanCron.Quartz.Converters;

/// <summary>
/// Converts between natural language and Quartz.NET schedules
/// Provides bidirectional conversion: natural language ↔ Quartz IScheduleBuilder
/// </summary>
public sealed class QuartzScheduleConverter : IQuartzScheduleConverter
{
    // Maximum input length to prevent DoS attacks via extremely long strings
    private const int MaxInputLength = 1000;

    private readonly IScheduleParser _parser;
    private readonly IScheduleFormatter _formatter;
    private readonly QuartzScheduleBuilder _quartzBuilder;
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
        _parser = parser ?? throw new ArgumentNullException(nameof(parser));
        _formatter = formatter ?? throw new ArgumentNullException(nameof(formatter));
        _localTimeZone = localTimeZone ?? throw new ArgumentNullException(nameof(localTimeZone));
        _quartzBuilder = new QuartzScheduleBuilder(clock ?? throw new ArgumentNullException(nameof(clock)));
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
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(naturalLanguage))
        {
            return new ParseResult<IScheduleBuilder>.Error("Natural language input cannot be empty", ParseErrorReason.NotUnderstood);
        }

        if (naturalLanguage.Length > MaxInputLength)
        {
            return new ParseResult<IScheduleBuilder>.Error(
                $"Natural language input exceeds maximum length of {MaxInputLength} characters", ParseErrorReason.NotUnderstood);
        }

        // Step 1: Parse natural language to ScheduleSpec
        var parseResult = _parser.Parse(naturalLanguage, options);
        if (parseResult is not ParseResult<ScheduleSpec>.Success success)
        {
            var error = (ParseResult<ScheduleSpec>.Error)parseResult;
            return new ParseResult<IScheduleBuilder>.Error(error.Message, error.Reason);
        }

        var spec = success.Value;

        if (!TimeZoneConverter.TryToTimeZoneInfo(spec.TimeZone, out _))
        {
            return new ParseResult<IScheduleBuilder>.Error(
                $"Quartz cannot use the time zone '{spec.TimeZone.Id}' because this computer does not recognize it. " +
                "Use a named time zone such as 'America/New_York'.",
                ParseErrorReason.NotSupportedByTarget);
        }

        // Step 2: Build Quartz schedule from ScheduleSpec
        try
        {
            var scheduleBuilder = _quartzBuilder.Build(spec);

            // Step 3: Apply misfire instruction to the schedule builder
            scheduleBuilder = MisfireInstructionHelper.ApplyMisfireInstruction(scheduleBuilder, misfireInstruction);

            return new ParseResult<IScheduleBuilder>.Success(scheduleBuilder) { Warnings = success.Warnings };
        }
        catch (FormatException ex) // Quartz rejects the cron expression, e.g. a year it does not support
        {
            return new ParseResult<IScheduleBuilder>.Error(
                $"Quartz cannot schedule '{naturalLanguage}': {DescribeRejection(spec, ex)}",
                ParseErrorReason.NotSupportedByTarget, ex);
        }
        catch (NotSupportedException ex) // Calendar intervals cannot skip days, e.g. every 2 weeks on weekdays
        {
            var days = spec.DayPattern == DayPattern.Weekends ? "weekends" : "weekdays";
            return new ParseResult<IScheduleBuilder>.Error(
                $"Quartz cannot schedule '{naturalLanguage}': it cannot limit a schedule counted in " +
                $"{spec.Unit.ToString().ToLowerInvariant()} to {days}",
                ParseErrorReason.NotSupportedByTarget, ex);
        }
    }

    // Quartz words its range errors plainly, but describes steps in cron terms
    private static string DescribeRejection(ScheduleSpec spec, FormatException ex)
    {
        if (spec.MinuteStep == 0 || spec.HourStep == 0 || spec.DayStep == 0)
        {
            return "a step of 0 never moves forward, so use 1 or more";
        }

        var largestStep = spec.Unit switch
        {
            IntervalUnit.Seconds or IntervalUnit.Minutes => 59,
            IntervalUnit.Hours => 23,
            IntervalUnit.Days => 31,
            _ => int.MaxValue
        };

        return spec.Interval > largestStep
            ? $"it cannot repeat every {spec.Interval} {spec.Unit.ToString().ToLowerInvariant()}, " +
              $"the largest step is {largestStep}"
            : ex.Message;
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

    /// <summary>
    /// Calculate the appropriate start time for a schedule with constraints
    /// </summary>
    /// <param name="naturalLanguage">Natural language schedule (e.g., "2w on sunday at 2pm")</param>
    /// <param name="referenceTime">Optional reference time (defaults to UTC now)</param>
    /// <param name="userTimezone">User's timezone for interpreting times (null = use Local timezone)</param>
    /// <returns>The calculated start time, or null if no special start time is needed</returns>
    internal ParseResult<DateTimeOffset?> CalculateStartTime(
        string naturalLanguage,
        DateTimeOffset? referenceTime = null,
        DateTimeZone? userTimezone = null)
    {
        return CalculateStartTime(
            naturalLanguage,
            new Parsing.ScheduleParserOptions { TimeZone = userTimezone ?? _localTimeZone },
            referenceTime);
    }

    internal ParseResult<DateTimeOffset?> CalculateStartTime(
        string naturalLanguage,
        Parsing.ScheduleParserOptions options,
        DateTimeOffset? referenceTime = null)
    {
        var parseResult = _parser.Parse(naturalLanguage, options);
        if (parseResult is not ParseResult<ScheduleSpec>.Success success)
        {
            var error = (ParseResult<ScheduleSpec>.Error)parseResult;
            return new ParseResult<DateTimeOffset?>.Error(error.Message, error.Reason);
        }

        var spec = success.Value;
        var startTime = _quartzBuilder.CalculateStartTime(spec, referenceTime);
        return new ParseResult<DateTimeOffset?>.Success(startTime) { Warnings = success.Warnings };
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
        ArgumentNullException.ThrowIfNull(options);

        // Get the schedule builder with misfire instruction applied
        // (ToQuartzSchedule validates input - null/empty/length checks)
        var scheduleResult = ToQuartzSchedule(naturalLanguage, options, misfireInstruction);
        if (scheduleResult is not ParseResult<IScheduleBuilder>.Success scheduleSuccess)
        {
            var error = (ParseResult<IScheduleBuilder>.Error)scheduleResult;
            return new ParseResult<TriggerBuilder<IJob>>.Error(error.Message, error.Reason, error.Exception);
        }

        // Calculate start time (null if not needed)
        var startTimeResult = CalculateStartTime(naturalLanguage, options);
        if (startTimeResult is not ParseResult<DateTimeOffset?>.Success startSuccess)
        {
            var error = (ParseResult<DateTimeOffset?>.Error)startTimeResult;
            return new ParseResult<TriggerBuilder<IJob>>.Error(error.Message, error.Reason, error.Exception);
        }

        // Create TriggerBuilder with schedule and optional start time
        var triggerBuilder = TriggerBuilder.Create()
            .WithSchedule(scheduleSuccess.Value);

        // Set start time if calculated (for CalendarInterval schedules with constraints)
        if (startSuccess.Value is { } startTime)
        {
            // Explicitly convert to UTC to ensure Quartz interprets it correctly
            triggerBuilder.StartAt(startTime.ToUniversalTime());
        }

        // Both steps parse the same phrase, so the union drops the repeated warnings
        return new ParseResult<TriggerBuilder<IJob>>.Success(triggerBuilder)
        {
            Warnings = [.. scheduleSuccess.Warnings.Union(startSuccess.Warnings)]
        };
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
