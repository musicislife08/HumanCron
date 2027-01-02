using NCrontab;
using NodaTime;

namespace HumanCron.Tests.Engines;

/// <summary>
/// NCrontab. Takes 5 fields, or 6 with seconds first. It knows nothing about time zones, so it steps
/// through the wall-clock time of the given zone.
/// </summary>
public sealed class NCrontabEngine : ICronEngine
{
    public IReadOnlyList<LocalDateTime> Next(string expression, DateTimeZone zone, Instant from, int count)
    {
        var fields = expression.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        var schedule = CrontabSchedule.Parse(
            expression, new CrontabSchedule.ParseOptions { IncludingSeconds = fields == 6 });

        var fireTimes = new List<LocalDateTime>();
        var after = from.InZone(zone).ToDateTimeUnspecified();
        while (fireTimes.Count < count)
        {
            // NCrontab returns the end of its search window when nothing else fires.
            var next = schedule.GetNextOccurrence(after);
            if (next == DateTime.MaxValue)
            {
                break;
            }

            fireTimes.Add(LocalDateTime.FromDateTime(next));
            after = next;
        }

        return fireTimes;
    }
}
