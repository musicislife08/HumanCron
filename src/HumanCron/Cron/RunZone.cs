using NodaTime;

namespace HumanCron.Cron;

/// <summary>
/// The time zone in which a scheduler reads cron text, and what messages call it
/// </summary>
/// <param name="Zone">The zone</param>
/// <param name="Name">"the server (UTC)"</param>
/// <param name="Where">"on the server (UTC)"</param>
internal sealed record RunZone(DateTimeZone Zone, string Name, string Where)
{
    /// <summary>
    /// UTC because the scheduler was told to use it, whatever the zone of the server is
    /// </summary>
    public static readonly RunZone Utc = new(DateTimeZone.Utc, "UTC", "in UTC");

    /// <summary>
    /// A zone that a job carries, or that of a person
    /// </summary>
    public static RunZone Of(DateTimeZone zone) => new(zone, zone.Id, $"in {zone.Id}");

    public static RunZone OfServer(DateTimeZone zone) => new(zone, $"the server ({zone.Id})", $"on the server ({zone.Id})");
}
