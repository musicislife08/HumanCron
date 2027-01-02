using HumanCron.Cron;
using NodaTime;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Quartz;

/// <summary>
/// Finds the next time that fits a schedule, in the user's zone
/// </summary>
internal static class FittingTimes
{
    /// <summary>
    /// Quartz refuses years that are further ahead than this
    /// </summary>
    public const int YearsAhead = 100;

    /// <summary>
    /// The first local time after now, or null when there is none within the years Quartz plans ahead
    /// </summary>
    /// <param name="schedule">The days and times that fit</param>
    /// <param name="now">The current time in the user's zone</param>
    /// <param name="mustExist">
    /// Whether to pass over a time that the clocks skip that day. Otherwise it fits until the clocks change. Quartz then
    /// runs it after the change.
    /// </param>
    public static LocalDateTime? FindNext(CronSchedule schedule, ZonedDateTime now, bool mustExist = false) =>
        (from day in schedule.FireDates(now.Year, now.Year + YearsAhead)
            let date = LocalDate.FromDateOnly(day)
            where date >= now.Date
            from time in TimesOfDay(schedule)
            let run = date + time
            let clock = now.Zone.MapLocal(run)
            where (clock.Count == 0 ? clock.EarlyInterval.End : clock.First().ToInstant()) > now.ToInstant()
            where !mustExist || clock.Count > 0
            select (LocalDateTime?)run).FirstOrDefault();

    /// <summary>
    /// The times at which a schedule runs on each of its days, in order
    /// </summary>
    public static IEnumerable<LocalTime> TimesOfDay(CronSchedule schedule) =>
        from hour in schedule.Hours.Values(0, 23)
        from minute in schedule.Minutes.Values(0, 59)
        from second in schedule.Seconds.Values(0, 59)
        select new LocalTime(hour, minute, second);
}
