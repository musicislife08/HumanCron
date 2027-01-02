using HumanCron.Utilities;
using NodaTime;
using System.Globalization;

namespace HumanCron.Quartz;

/// <summary>
/// Writes a moment for messages
/// </summary>
internal static class MomentText
{
    private static readonly Instant FirstDay = Instant.FromUtc(1, 1, 3, 0, 0);
    private static readonly Instant LastDay = Instant.FromUtc(9999, 12, 30, 0, 0);

    /// <summary>
    /// "January 8, 2027 at 5pm (America/New_York)"
    /// </summary>
    public static string Write(Instant moment, DateTimeZone zone)
    {
        // A few hours later can be after the last date there is
        zone = moment >= LastDay || moment <= FirstDay ? DateTimeZone.Utc : zone;
        var local = moment.InZone(zone);
        return $"{local.Date.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture)} at {PhraseText.Time(local.TimeOfDay.ToTimeOnly())} ({zone.Id})";
    }
}
