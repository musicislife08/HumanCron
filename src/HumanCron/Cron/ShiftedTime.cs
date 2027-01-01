using HumanCron.Utilities;
using System;

namespace HumanCron.Cron;

/// <summary>
/// A time of day in the user's zone and the same moment on the server
/// </summary>
/// <param name="Original">The time in the user's zone</param>
/// <param name="Shifted">The time on the server</param>
/// <param name="Days">How many days later it is on the server: 0 on the same day, -1 on the day before</param>
internal sealed record ShiftedTime(TimeOnly Original, TimeOnly Shifted, int Days)
{
    /// <summary>
    /// The moved time, with the day when that is another one: "6am the next day"
    /// </summary>
    public string Name => PhraseText.Time(Shifted) + (Days == 0 ? "" : $" {PhraseText.OtherDay(Days)}");

    public static ShiftedTime Create(TimeOnly original, TimeSpan difference)
    {
        var shifted = original.Add(difference, out var days);
        return new ShiftedTime(original, shifted, days);
    }
}
