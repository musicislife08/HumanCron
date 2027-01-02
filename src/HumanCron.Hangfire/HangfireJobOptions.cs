using Hangfire;
using HumanCron.Models;
using HumanCron.Utilities;
using NodaTime;
using System;

namespace HumanCron.Hangfire;

/// <summary>
/// The options a recurring job is saved with. Hangfire runs the job in the time zone they contain.
/// </summary>
internal static class HangfireJobOptions
{
    /// <summary>
    /// A copy of the caller's options with the zone to run in: the user's zone, the zone already in the options, or
    /// UTC. An error when this computer does not know the user's zone.
    /// </summary>
    public static ParseResult<RecurringJobOptions> Create(RecurringJobOptions? options, DateTimeZone? userTimeZone)
    {
        // Without a zone of its own, Hangfire's default is UTC
        options ??= new RecurringJobOptions();
        var timeZone = userTimeZone is null ? options.TimeZone : Find(userTimeZone);
        if (timeZone is null)
        {
            return new ParseResult<RecurringJobOptions>.Error(
                $"This computer does not know the time zone \"{userTimeZone?.Id}\", and Hangfire needs it to run the job. " +
                "Use a zone such as \"America/New_York\".",
                ParseErrorReason.NotSupportedByTarget);
        }

        return new ParseResult<RecurringJobOptions>.Success(new RecurringJobOptions
        {
            TimeZone = timeZone,
            MisfireHandling = options.MisfireHandling,
#pragma warning disable CS0618 // Hangfire still saves this queue, so a copy without it would move the job to another queue
            QueueName = options.QueueName
#pragma warning restore CS0618
        });
    }

    /// <summary>
    /// Hangfire saves only the name of the zone and looks it up for each run, so a zone that exists only as an object
    /// does not work
    /// </summary>
    private static TimeZoneInfo? Find(DateTimeZone zone) =>
        TimeZoneConverter.TryToTimeZoneInfo(zone, out var converted) &&
        TimeZoneInfo.TryFindSystemTimeZoneById(converted.Id, out var known)
            ? known
            : null;
}
