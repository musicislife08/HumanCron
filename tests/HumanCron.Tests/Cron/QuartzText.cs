using HumanCron.Cron;
using HumanCron.Cron.Days;

namespace HumanCron.Tests.Cron;

/// <summary>
/// Writes a schedule as plain value lists, so that Quartz can run it. Only for tests.
/// </summary>
internal static class QuartzText
{
    public static string Write(CronSchedule schedule)
    {
        var day = schedule.Day switch
        {
            EveryDay => "*",
            DaysOfMonth days => Join(days.Days, 1, 31),
            LastDay { DaysBefore: 0 } => "L",
            LastDay last => $"L-{last.DaysBefore}",
            LastWeekday => "LW",
            NearestWeekday nearest => $"{nearest.Day}W",
            _ => "?"
        };
        var weekday = schedule.Day switch
        {
            DaysOfWeek days => string.Join(",", days.Days.Select(Name)),
            NthWeekday nth => $"{Name(nth.Day)}#{nth.Nth}",
            LastDayOfWeek last => $"{Name(last.Day)}L",
            _ => day == "?" ? throw new ArgumentException($"Unknown day rule: {schedule.Day}") : "?"
        };

        return $"{Join(schedule.Seconds, 0, 59)} {Join(schedule.Minutes, 0, 59)} {Join(schedule.Hours, 0, 23)} " +
               $"{day} {Join(schedule.Months, 1, 12)} {weekday} {schedule.Year?.ToString() ?? "*"}";
    }

    private static string Join(CronField field, int min, int max) => string.Join(",", field.Values(min, max));

    private static string Name(DayOfWeek day) => day.ToString()[..3].ToUpperInvariant();
}
