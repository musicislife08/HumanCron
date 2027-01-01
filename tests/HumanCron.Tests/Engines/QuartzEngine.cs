using NodaTime;
using Quartz;

namespace HumanCron.Tests.Engines;

/// <summary>Quartz cron expressions: 6 fields, or 7 with a year.</summary>
public sealed class QuartzEngine : ICronEngine
{
    public IReadOnlyList<LocalDateTime> Next(string expression, DateTimeZone zone, Instant from, int count)
    {
        var parsed = new CronExpression(expression, TimeZoneInfo.FindSystemTimeZoneById(zone.Id));

        var fireTimes = new List<LocalDateTime>();
        var after = from.ToDateTimeOffset();
        while (fireTimes.Count < count && parsed.GetNextValidTimeAfter(after) is { } next)
        {
            fireTimes.Add(Instant.FromDateTimeOffset(next).InZone(zone).LocalDateTime);
            after = next;
        }

        return fireTimes;
    }
}
