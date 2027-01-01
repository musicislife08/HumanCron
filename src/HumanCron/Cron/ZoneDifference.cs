using NodaTime;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// How far the clocks of two time zones are apart
/// </summary>
internal static class ZoneDifference
{
    /// <summary>
    /// The seconds to add to a time in one zone to get the time in the other. A number instead of an
    /// <see cref="Offset"/>, because that ends at 18 hours and zones can be 26 hours apart.
    /// </summary>
    public static int InSeconds(DateTimeZone from, DateTimeZone to, Instant at) =>
        to.GetUtcOffset(at).Seconds - from.GetUtcOffset(at).Seconds;

    /// <summary>
    /// The periods with one difference each, in order. The last one ends at the given moment.
    /// </summary>
    public static IEnumerable<DifferencePeriod> Periods(DateTimeZone from, DateTimeZone to, Instant start, Instant end)
    {
        var seconds = InSeconds(from, to, start);
        for (var next = NextClockChange(from, to, start); next is { } change && change < end; next = NextClockChange(from, to, change))
        {
            // Both clocks can change together, which keeps the difference.
            if (InSeconds(from, to, change) is var changed && changed != seconds)
            {
                yield return new DifferencePeriod(start, change, seconds);
                start = change;
                seconds = changed;
            }
        }

        yield return new DifferencePeriod(start, end, seconds);
    }

    private static Instant? NextClockChange(DateTimeZone from, DateTimeZone to, Instant after)
    {
        var ends = new[] { from, to }.Select(zone => zone.GetZoneInterval(after))
            .Where(interval => interval.HasEnd).Select(interval => interval.End).ToList();
        return ends.Count == 0 ? null : ends.Min();
    }
}
