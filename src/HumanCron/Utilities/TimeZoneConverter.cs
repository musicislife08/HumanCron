using NodaTime;
using NodaTime.TimeZones;
using System;
using System.Diagnostics.CodeAnalysis;

namespace HumanCron.Utilities;

/// <summary>
/// Helper to convert between NodaTime DateTimeZone and BCL TimeZoneInfo
/// Required for schedulers that store a TimeZoneInfo with a job, such as Quartz.NET and Hangfire
/// Uses NodaTime's built-in BclDateTimeZone for conversion
/// </summary>
internal static class TimeZoneConverter
{
    /// <summary>
    /// Convert NodaTime DateTimeZone to BCL TimeZoneInfo
    /// </summary>
    /// <param name="dateTimeZone">NodaTime timezone</param>
    /// <returns>Equivalent BCL TimeZoneInfo</returns>
    public static TimeZoneInfo ToTimeZoneInfo(DateTimeZone dateTimeZone)
    {
        ArgumentNullException.ThrowIfNull(dateTimeZone);

        return TryToTimeZoneInfo(dateTimeZone, out var timeZoneInfo)
            ? timeZoneInfo
            : throw new InvalidOperationException(
                $"Could not convert DateTimeZone '{dateTimeZone.Id}' to TimeZoneInfo. " +
                $"Ensure the timezone is available on this system (.NET 10 with ICU support required).");
    }

    /// <summary>
    /// Convert NodaTime DateTimeZone to BCL TimeZoneInfo, if this system knows the zone
    /// </summary>
    /// <param name="dateTimeZone">NodaTime timezone</param>
    /// <param name="timeZoneInfo">Equivalent BCL TimeZoneInfo</param>
    /// <returns>False when the system has no such zone</returns>
    public static bool TryToTimeZoneInfo(DateTimeZone dateTimeZone, [NotNullWhen(true)] out TimeZoneInfo? timeZoneInfo)
    {
        ArgumentNullException.ThrowIfNull(dateTimeZone);

        // If it's already a BclDateTimeZone, extract the original
        if (dateTimeZone is BclDateTimeZone bclZone)
        {
            timeZoneInfo = bclZone.OriginalZone;
            return true;
        }

        // Special case for UTC
        if (dateTimeZone == DateTimeZone.Utc)
        {
            timeZoneInfo = TimeZoneInfo.Utc;
            return true;
        }

        // For TZDB zones, try to find by ID (works with IANA IDs on .NET 10)
        try
        {
            timeZoneInfo = TimeZoneInfo.FindSystemTimeZoneById(dateTimeZone.Id);
            return true;
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            timeZoneInfo = null;
            return false;
        }
    }

    /// <summary>
    /// Convert BCL TimeZoneInfo to NodaTime DateTimeZone
    /// </summary>
    /// <param name="timeZoneInfo">BCL timezone</param>
    /// <returns>Equivalent NodaTime DateTimeZone</returns>
    public static DateTimeZone ToDateTimeZone(TimeZoneInfo timeZoneInfo)
    {
        ArgumentNullException.ThrowIfNull(timeZoneInfo);

        // Use NodaTime's built-in BCL conversion
        return BclDateTimeZone.FromTimeZoneInfo(timeZoneInfo);
    }
}
