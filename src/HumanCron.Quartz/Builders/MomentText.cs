using HumanCron.Utilities;
using NodaTime;
using System.Globalization;

namespace HumanCron.Quartz;

/// <summary>
/// Writes a moment for messages
/// </summary>
internal static class MomentText
{
    /// <summary>
    /// "January 8, 2027 at 5pm (America/New_York)"
    /// </summary>
    public static string Write(Instant moment, DateTimeZone zone)
    {
        var local = moment.InZone(zone);
        return $"{local.Date.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture)} at {PhraseText.Time(local.TimeOfDay.ToTimeOnly())} ({zone.Id})";
    }
}
