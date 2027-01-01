using NodaTime;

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
}
