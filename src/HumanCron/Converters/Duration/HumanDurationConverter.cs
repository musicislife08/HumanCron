using HumanCron.Abstractions;
using HumanCron.Formatting;
using HumanCron.Models;
using HumanCron.Parsing;
using NodaTime;
using System;

namespace HumanCron.Converters.Duration;

/// <summary>
/// Converts between natural language and durations/instants
/// Provides bidirectional conversion: natural language ↔ TimeSpan/DateTimeOffset
/// </summary>
public sealed class HumanDurationConverter : IHumanDurationConverter
{
    // Maximum input length to prevent DoS attacks via extremely long strings
    private const int MaxInputLength = 1000;

    private readonly IClock _clock;

    /// <summary>
    /// Internal constructor for dependency injection (tests only)
    /// </summary>
    /// <param name="clock">Clock for date/time operations (SystemClock.Instance in production, FakeClock in tests)</param>
    internal HumanDurationConverter(IClock clock)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    /// <summary>
    /// Create a new duration converter (production use)
    /// </summary>
    public static HumanDurationConverter Create() => new(SystemClock.Instance);

    /// <inheritdoc/>
    public ParseResult<TimeSpan> ParseDuration(string duration)
    {
        var parseResult = ParsePeriod(duration);
        if (parseResult is not ParseResult<Period>.Success success)
        {
            var error = (ParseResult<Period>.Error)parseResult;
            return new ParseResult<TimeSpan>.Error(error.Message, error.Reason);
        }

        var period = success.Value;
        if (period.Years != 0 || period.Months != 0)
        {
            return new ParseResult<TimeSpan>.Error(
                $"'{duration}' contains a calendar unit (months/years) with no fixed length. " +
                "Use ToFutureTime/ToNaturalDuration for calendar-aware math against an anchor.", ParseErrorReason.NotSupportedByTarget);
        }

        try
        {
            return new ParseResult<TimeSpan>.Success(FixedDuration(period).ToTimeSpan()) { Warnings = success.Warnings };
        }
        catch (Exception ex) when (IsOutOfRange(ex))
        {
            return new ParseResult<TimeSpan>.Error(
                $"'{duration}' is too long to represent", ParseErrorReason.NotSupportedByTarget, ex);
        }
    }

    /// <inheritdoc/>
    public string FormatDuration(TimeSpan duration)
    {
        var period = Period.FromTicks(duration.Ticks).Normalize();
        return DurationFormatter.Format(period);
    }

    /// <inheritdoc/>
    public ParseResult<DateTimeOffset> ToFutureTime(
        string duration,
        DateTimeOffset? anchor = null,
        DateTimeZone? timeZone = null)
    {
        var parseResult = ParsePeriod(duration);
        if (parseResult is not ParseResult<Period>.Success success)
        {
            var error = (ParseResult<Period>.Error)parseResult;
            return new ParseResult<DateTimeOffset>.Error(error.Message, error.Reason);
        }

        var period = success.Value;
        var anchorValue = anchor ?? _clock.GetCurrentInstant().ToDateTimeOffset();

        try
        {
            var result = timeZone is null
                ? AddPeriodNaive(anchorValue, period)
                : AddPeriodPrecise(anchorValue, period, timeZone);

            return new ParseResult<DateTimeOffset>.Success(result) { Warnings = success.Warnings };
        }
        catch (Exception ex) when (IsOutOfRange(ex))
        {
            return new ParseResult<DateTimeOffset>.Error(
                $"'{duration}' from {anchorValue:yyyy-MM-dd} reaches past the supported dates (years 1 to 9999)",
                ParseErrorReason.NotSupportedByTarget, ex);
        }
    }

    /// <inheritdoc/>
    public ParseResult<string> ToNaturalDuration(
        DateTimeOffset target,
        DateTimeOffset? anchor = null,
        DateTimeZone? timeZone = null)
    {
        var anchorValue = anchor ?? _clock.GetCurrentInstant().ToDateTimeOffset();

        try
        {
            var period = timeZone is null
                ? PeriodBetweenNaive(anchorValue, target)
                : PeriodBetweenPrecise(anchorValue, target, timeZone);

            return new ParseResult<string>.Success(DurationFormatter.Format(period));
        }
        catch (Exception ex) when (IsOutOfRange(ex))
        {
            return new ParseResult<string>.Error(
                $"The time from {anchorValue:yyyy-MM-dd} to {target:yyyy-MM-dd} cannot be worked out, " +
                "because one of the dates falls outside the supported years in this time zone",
                ParseErrorReason.NotSupportedByTarget, ex);
        }
    }

    // NodaTime and DateTimeOffset report a value outside their range with any of these three
    private static bool IsOutOfRange(Exception ex) =>
        ex is OverflowException or ArgumentOutOfRangeException or InvalidOperationException;

    private static ParseResult<Period> ParsePeriod(string duration)
    {
        duration ??= "";

        if (duration.Length > MaxInputLength)
        {
            return new ParseResult<Period>.Error(
                $"Duration input exceeds maximum length of {MaxInputLength} characters", ParseErrorReason.NotUnderstood);
        }

        return DurationParser.Parse(duration);
    }

    // Splits a Period into its calendar component (Years/Months - navigated via LocalDateTime,
    // which is where DST/month-end ambiguity actually lives) and its fixed component (Weeks/
    // Days/Hours/Minutes/Seconds/Milliseconds - added as a physical Duration, which is DST-
    // agnostic by construction). Without this split, adding the WHOLE period through
    // LocalDateTime.Plus would make even a plain "90 minutes" sensitive to DST whenever the
    // addition straddles a transition - which contradicts "fixed-unit durations produce the
    // identical result under both modes" and was caught by testing AddPeriodNaive/
    // AddPeriodPrecise against a DST boundary before this split existed.
    private static Period CalendarOnly(Period period) =>
        new PeriodBuilder { Years = period.Years, Months = period.Months }.Build();

    // Not Period.ToDuration(): it counts in 64-bit nanoseconds and overflows after about 106,000 days
    private static NodaTime.Duration FixedDuration(Period period) =>
        NodaTime.Duration.FromDays(checked(period.Weeks * 7 + period.Days))
        + NodaTime.Duration.FromHours(period.Hours)
        + NodaTime.Duration.FromMinutes(period.Minutes)
        + NodaTime.Duration.FromSeconds(period.Seconds)
        + NodaTime.Duration.FromMilliseconds(period.Milliseconds);

    private static DateTimeOffset AddPeriodNaive(DateTimeOffset anchor, Period period)
    {
        var offsetDateTime = OffsetDateTime.FromDateTimeOffset(anchor);
        var afterCalendar = new OffsetDateTime(
            offsetDateTime.LocalDateTime.Plus(CalendarOnly(period)), offsetDateTime.Offset);
        return afterCalendar.Plus(FixedDuration(period)).ToDateTimeOffset();
    }

    private static DateTimeOffset AddPeriodPrecise(DateTimeOffset anchor, Period period, DateTimeZone timeZone)
    {
        var zonedDateTime = Instant.FromDateTimeOffset(anchor).InZone(timeZone);
        var afterCalendar = timeZone.AtLeniently(zonedDateTime.LocalDateTime.Plus(CalendarOnly(period)));
        return afterCalendar.Plus(FixedDuration(period)).ToDateTimeOffset();
    }

    private static Period PeriodBetweenNaive(DateTimeOffset anchor, DateTimeOffset target)
    {
        var anchorOffsetDateTime = OffsetDateTime.FromDateTimeOffset(anchor);
        var targetOffsetDateTime = OffsetDateTime.FromDateTimeOffset(target);

        var calendarPeriod = Period.Between(
            anchorOffsetDateTime.LocalDateTime, targetOffsetDateTime.LocalDateTime,
            PeriodUnits.Years | PeriodUnits.Months);

        var afterCalendar = new OffsetDateTime(
            anchorOffsetDateTime.LocalDateTime.Plus(calendarPeriod), anchorOffsetDateTime.Offset);

        var remainder = targetOffsetDateTime.ToInstant() - afterCalendar.ToInstant();
        var remainderPeriod = Period.FromTicks(remainder.ToTimeSpan().Ticks).Normalize();

        return calendarPeriod + remainderPeriod;
    }

    private static Period PeriodBetweenPrecise(DateTimeOffset anchor, DateTimeOffset target, DateTimeZone timeZone)
    {
        var anchorZoned = Instant.FromDateTimeOffset(anchor).InZone(timeZone);
        var targetZoned = Instant.FromDateTimeOffset(target).InZone(timeZone);

        var calendarPeriod = Period.Between(
            anchorZoned.LocalDateTime, targetZoned.LocalDateTime,
            PeriodUnits.Years | PeriodUnits.Months);

        var afterCalendar = timeZone.AtLeniently(anchorZoned.LocalDateTime.Plus(calendarPeriod));

        var remainder = targetZoned.ToInstant() - afterCalendar.ToInstant();
        var remainderPeriod = Period.FromTicks(remainder.ToTimeSpan().Ticks).Normalize();

        return calendarPeriod + remainderPeriod;
    }
}
