using HumanCron.Cron;
using HumanCron.Cron.Days;
using HumanCron.Models.Internal;
using NodaTime;
using System;
using System.Collections.Generic;
using System.Linq;
using Duration = NodaTime.Duration;
using IntervalUnit = HumanCron.Models.Internal.IntervalUnit;

namespace HumanCron.Quartz;

/// <summary>
/// An interval of days, weeks or longer that counts from a start: a schedule that runs only in every second week, or
/// in every fifth month
/// </summary>
/// <param name="Interval">2 for every second week</param>
/// <param name="Unit">Days, weeks, months, or years when the phrase names a month</param>
/// <param name="Fitting">Every day and time that fits the phrase, if it ran in every week or month</param>
/// <param name="NamesDay">Whether the phrase names the day. Otherwise it is the day of the start.</param>
/// <param name="NamesStart">
/// Whether the phrase says anything besides the interval. Otherwise the day and the time are those at which the
/// trigger starts.
/// </param>
internal sealed record QuartzRecurrence(int Interval, IntervalUnit Unit, CronSchedule Fitting, bool NamesDay, bool NamesStart)
{
    /// <param name="spec">A schedule without problems of its own, in its largest unit</param>
    public static QuartzRecurrence Create(ScheduleSpec spec)
    {
        var namesMonth = spec.Month is not MonthSpecifier.None;
        var day = DayRuleReader.OfMonth(spec).Concat<DayRule>(DayRuleReader.OfWeek(spec)).FirstOrDefault();
        var yearly = spec.Unit == IntervalUnit.Years;

        // "every 2 years in april" runs on the 1st, like "every year in april"
        var namesDay = day is not null || (yearly && namesMonth);
        var fitting = CronScheduleBuilder.Build(spec with { Interval = 1 });

        return new QuartzRecurrence(
            // Without a month, the years count from the month of the start
            yearly && !namesMonth ? spec.Interval * 12 : spec.Interval,
            yearly && !namesMonth ? IntervalUnit.Months : spec.Unit,
            (fitting with
            {
                Months = namesMonth ? fitting.Months : new AnyValue(),
                Day = namesDay ? fitting.Day : new EveryDay()
            }).RunBy(CronDialect.Quartz),
            namesDay,
            spec != new ScheduleSpec { Interval = spec.Interval, Unit = spec.Unit, TimeZone = spec.TimeZone });
    }

    /// <summary>
    /// The first run after now, or null when there is none
    /// </summary>
    public LocalDateTime? FindFirstRun(ZonedDateTime now) =>
        NamesStart ? FittingTimes.FindNext(Fitting, now, mustExist: !NamesDay) : now.LocalDateTime;

    /// <summary>
    /// The dates it runs on when it counts from the given date, as far as Quartz plans ahead
    /// </summary>
    public IEnumerable<DateOnly> Dates(LocalDate start) =>
        from date in Fitting.FireDates(start.Year, start.Year + FittingTimes.YearsAhead)
        let day = LocalDate.FromDateOnly(date)
        where day >= start && IsCounted(start, day) && (NamesDay || IsSameDay(start, day))
        select date;

    /// <summary>
    /// The schedule with only the months that the interval reaches
    /// </summary>
    public CronSchedule WithReachedMonths(LocalDate start)
    {
        if (Unit != IntervalUnit.Months)
        {
            return Fitting;
        }

        var first = new LocalDate(start.Year, start.Month, 1);
        var months = Enumerable.Range(0, 12).Select(count => first.PlusMonths(count * Interval))
            .Where(month => Fitting.Year is null || month.Year == Fitting.Year)
            .Select(month => month.Month).ToList();
        return Fitting with { Months = new ValueList(months) };
    }

    /// <summary>
    /// When the trigger must start so that the given run is its first one
    /// </summary>
    public Instant StartFor(LocalDateTime firstRun, DateTimeZone zone)
    {
        var mapping = zone.MapLocal(firstRun);
        if (mapping.Count > 0)
        {
            return firstRun.InZoneLeniently(zone).ToInstant();
        }

        // The clocks skip this time. Quartz runs it after the change, but only when the trigger starts before it.
        var beforeChange = mapping.EarlyInterval.End - Duration.FromSeconds(1);
        return beforeChange.InZone(zone).Date == firstRun.Date
            ? beforeChange
            : (EndOfPreviousPeriod(firstRun.Date) + new LocalTime(23, 59, 59)).InZoneLeniently(zone).ToInstant();
    }

    /// <summary>
    /// The clocks skip midnight, and the day before can belong to another week or month. So the trigger starts at the
    /// very end of the last week, month or year that counts, after all of its runs.
    /// </summary>
    private LocalDate EndOfPreviousPeriod(LocalDate date) => Unit switch
    {
        IntervalUnit.Weeks => StartOfWeek(date).PlusWeeks(-Interval).PlusDays(6),
        IntervalUnit.Months => new LocalDate(date.Year, date.Month, 1).PlusMonths(1 - Interval).PlusDays(-1),
        IntervalUnit.Years => new LocalDate(date.Year - Interval, 12, 31),
        _ => throw new InvalidOperationException($"{Unit} never name their day, so they start at a time that exists.")
    };

    private bool IsCounted(LocalDate start, LocalDate date) => Unit switch
    {
        IntervalUnit.Days => Period.DaysBetween(start, date) % Interval == 0,
        IntervalUnit.Weeks => Period.DaysBetween(StartOfWeek(start), StartOfWeek(date)) / 7 % Interval == 0,
        IntervalUnit.Months => ((date.Year - start.Year) * 12 + date.Month - start.Month) % Interval == 0,
        IntervalUnit.Years => (date.Year - start.Year) % Interval == 0,
        _ => throw new InvalidOperationException($"{Unit} do not count days.")
    };

    /// <summary>
    /// Whether the day is the one that Quartz takes from the start. A month that is too short uses its last day.
    /// </summary>
    private bool IsSameDay(LocalDate start, LocalDate date) => Unit switch
    {
        IntervalUnit.Days => true,
        IntervalUnit.Weeks => date.DayOfWeek == start.DayOfWeek,
        _ => date.Day == Math.Min(start.Day, DateTime.DaysInMonth(date.Year, date.Month))
    };

    /// <summary>Weeks start on Sunday, as in cron</summary>
    private static LocalDate StartOfWeek(LocalDate date) => date.PlusDays(-((int)date.DayOfWeek % 7));
}
