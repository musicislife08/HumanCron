using HumanCron.Parsing;
using System;

namespace HumanCron.Validation;

/// <summary>
/// The limit of <see cref="ScheduleParserOptions.MinInterval"/> for one phrase. The parser checks the phrase, and a
/// converter checks the schedule that will run.
/// </summary>
/// <param name="MinInterval">The smallest gap allowed between two runs</param>
/// <param name="Phrase">The phrase as the user wrote it</param>
internal sealed record MinIntervalFloor(TimeSpan MinInterval, string Phrase)
{
    /// <summary>
    /// The message when a schedule runs more often than the floor allows, or null when it is fine
    /// </summary>
    /// <param name="tightestGap">The smallest gap between two runs</param>
    public string? FindViolation(TimeSpan tightestGap) =>
        tightestGap < MinInterval
            ? $"'{Phrase}' runs more often than the minimum allowed interval of {Format(MinInterval)}"
            : null;

    /// <summary>
    /// Format a TimeSpan floor value for the MinInterval violation error message, in the
    /// largest whole unit that evenly divides it (e.g. 15 minutes, 2 hours, 1 day).
    /// Not a general-purpose duration formatter - scoped to this one error message.
    /// </summary>
    private static string Format(TimeSpan floor)
    {
        if (floor.Ticks % TimeSpan.TicksPerDay == 0 && floor.Ticks / TimeSpan.TicksPerDay >= 1)
        {
            var days = floor.Ticks / TimeSpan.TicksPerDay;
            return days == 1 ? "1 day" : $"{days} days";
        }

        if (floor.Ticks % TimeSpan.TicksPerHour == 0 && floor.Ticks / TimeSpan.TicksPerHour >= 1)
        {
            var hours = floor.Ticks / TimeSpan.TicksPerHour;
            return hours == 1 ? "1 hour" : $"{hours} hours";
        }

        if (floor.Ticks % TimeSpan.TicksPerMinute == 0 && floor.Ticks / TimeSpan.TicksPerMinute >= 1)
        {
            var minutes = floor.Ticks / TimeSpan.TicksPerMinute;
            return minutes == 1 ? "1 minute" : $"{minutes} minutes";
        }

        var seconds = (long)floor.TotalSeconds;
        return seconds == 1 ? "1 second" : $"{seconds} seconds";
    }
}
