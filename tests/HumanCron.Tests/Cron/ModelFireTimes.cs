using HumanCron.Cron;
using NodaTime;

namespace HumanCron.Tests.Cron;

/// <summary>
/// The fire times the neutral model describes, to compare with those of a real scheduler
/// </summary>
internal static class ModelFireTimes
{
    public static IReadOnlyList<LocalDateTime> Next(CronSchedule schedule, LocalDateTime after, int count) =>
        (from date in schedule.FireDates(after.Year, after.Year + 60)
            where LocalDate.FromDateOnly(date) >= after.Date
            from hour in schedule.Hours.Values(0, 23)
            from minute in schedule.Minutes.Values(0, 59)
            from second in schedule.Seconds.Values(0, 59)
            let time = LocalDate.FromDateOnly(date) + new LocalTime(hour, minute, second)
            where time > after
            select time).Take(count).ToList();
}
