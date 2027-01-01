using HumanCron.Cron;
using HumanCron.Cron.Days;
using HumanCron.Models.Internal;
using HumanCron.Validation;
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
/// <param name="Interval">2 for every second week, or 1 when only the days need a rule</param>
/// <param name="Unit">Days, weeks, months or years</param>
/// <param name="Fitting">Every day and time that fits the phrase, if it ran in every week or month</param>
/// <param name="NamesDay">Whether the phrase names the day. Otherwise it is the day of the start.</param>
/// <param name="NamesStart">
/// Whether the phrase says anything besides the interval. Otherwise the day and the time are those at which the
/// trigger starts.
/// </param>
internal sealed record QuartzRecurrence(int Interval, IntervalUnit Unit, CronSchedule Fitting, bool NamesDay, bool NamesStart)
{
    /// <summary>
    /// The day on which a counted week starts. That is Sunday, as in cron, unless it would split a weekend.
    /// </summary>
    public DayOfWeek WeekStart { get; init; } = DayOfWeek.Sunday;

    /// <param name="spec">A schedule without problems of its own, in its largest unit</param>
    public static QuartzRecurrence Create(ScheduleSpec spec) => Create(
        spec, CronScheduleBuilder.Build(spec with { Interval = 1 }), DayRuleReader.OfMonth(spec).Concat<DayRule>(DayRuleReader.OfWeek(spec)).FirstOrDefault());

    /// <param name="spec">The interval in its largest unit, and what the phrase names</param>
    /// <param name="fitting">The schedule if it ran in every week or month</param>
    /// <param name="day">The days that are named, or null when the phrase leaves them open</param>
    public static QuartzRecurrence Create(ScheduleSpec spec, CronSchedule fitting, DayRule? day)
    {
        var namesMonth = spec.Month is not MonthSpecifier.None;
        var yearly = spec.Unit == IntervalUnit.Years;
        var namesStart = day is not null || spec != new ScheduleSpec { Interval = spec.Interval, Unit = spec.Unit, TimeZone = spec.TimeZone };

        // Several years fill in January and the 1st, like "every year". Without a month in the rule, a start in February
        // would never find a 31st, and Quartz fails when it finds no run.
        var fillsInDate = yearly && namesStart;
        var namesDay = day is not null || fillsInDate;

        return new QuartzRecurrence(
            spec.Interval,
            spec.Unit,
            (fitting with
            {
                Months = namesMonth || fillsInDate ? fitting.Months : new AnyValue(),
                Day = day ?? (namesDay ? fitting.Day : new EveryDay())
            }).RunBy(CronDialect.Quartz),
            namesDay,
            namesStart).WithWholeRows();
    }

    /// <summary>
    /// The same with the week start that phrases mean: Saturday and Sunday are one weekend, and Friday to Monday is one long weekend. Every row of
    /// weekdays from Saturday to Sunday stays together in one counted week.
    /// </summary>
    public QuartzRecurrence WithWholeRows() => this with
    {
        WeekStart = Unit == IntervalUnit.Weeks && Interval > 1 && Fitting.Day is DaysOfWeek weekdays ? StartOfRow(weekdays.Days) : DayOfWeek.Sunday
    };

    private static DayOfWeek StartOfRow(IReadOnlyList<DayOfWeek> days)
    {
        var starts = days.Where(day => !days.Contains((DayOfWeek)(((int)day + 6) % 7))).ToList();
        return days.Contains(DayOfWeek.Saturday) && days.Contains(DayOfWeek.Sunday) && starts is [var start] ? start : DayOfWeek.Sunday;
    }

    /// <summary>
    /// Whether it runs at other times when it starts at another time
    /// </summary>
    public bool CountsFromStart => NamesStart && (Interval > 1 || !NamesDay || Fitting.Year is not null);

    /// <summary>
    /// The first run after now, or null when there is none
    /// </summary>
    public LocalDateTime? FindFirstRun(ZonedDateTime now) =>
        NamesStart ? FittingTimes.FindNext(Fitting, now, mustExist: !NamesDay || Unit == IntervalUnit.Days) : now.LocalDateTime;

    /// <summary>
    /// Whether there is no second run as far as Quartz plans ahead. Quartz fails when it looks for the next run and finds
    /// none. The end of a year prevents that.
    /// </summary>
    public bool RunsOnce(LocalDate start) => Fitting.Year is null && !Dates(start).Skip(1).Any();

    /// <summary>
    /// The dates it runs on when it counts from the given date, as far as Quartz plans ahead
    /// </summary>
    public IEnumerable<DateOnly> Dates(LocalDate start) =>
        from date in Fitting.FireDates(start.Year, start.Year + FittingTimes.YearsAhead)
        let day = LocalDate.FromDateOnly(date)
        where day >= start && IsCounted(start, day) && (NamesDay || IsSameDay(start, day))
        select date;

    /// <summary>
    /// The runs when it counts from its first one, as far as Quartz plans ahead. They are on the clock, so one that the clocks skip is included.
    /// </summary>
    public IEnumerable<LocalDateTime> Runs(LocalDateTime firstRun) =>
        from date in Dates(firstRun.Date)
        from time in NamesStart ? FittingTimes.TimesOfDay(Fitting) : [firstRun.TimeOfDay]
        let run = LocalDate.FromDateOnly(date) + time
        where run >= firstRun
        select run;

    /// <summary>
    /// The smallest gap between two runs
    /// </summary>
    public TimeSpan ShortestGap(LocalDate start)
    {
        if (NamesStart)
        {
            return TightestGapCalculator.Calculate(Fitting, Dates(start));
        }

        // The caller decides when it starts, so every day it can start on counts. Without a February 29 in 2100, 4 years from
        // a start before it are a day shorter than all others.
        return Unit switch
        {
            IntervalUnit.Days => TimeSpan.FromDays(Interval),
            IntervalUnit.Weeks => TimeSpan.FromDays(7) * Interval,
            _ => TimeSpan.FromDays((
                from firstMonth in new[] { new LocalDate(2000, 1, 1), new LocalDate(2096, 3, 1) }
                from month in Enumerable.Range(0, 48).Select(firstMonth.PlusMonths)
                let next = month.PlusMonths(Unit == IntervalUnit.Years ? Interval * 12 : Interval)
                from day in Enumerable.Range(1, 31)
                select Period.DaysBetween(WithDay(month, day), WithDay(next, day))).Min())
        };
    }

    /// <summary>
    /// The months it can run in when it counts from the given date, as far as Quartz plans ahead. Each is its first day.
    /// </summary>
    /// <param name="start">The date of the first run</param>
    /// <param name="now">
    /// The current date. A count of years also reaches the months before the first run that are still to come. They have no
    /// run because they lack the day.
    /// </param>
    public IReadOnlyList<DateOnly> ReachedMonths(LocalDate start, LocalDate now) => (
        from count in Enumerable.Range(0, FittingTimes.YearsAhead * 12 + 1)
        let first = Unit == IntervalUnit.Years && now.Year == start.Year ? now : start
        let month = new LocalDate(first.Year, first.Month, 1).PlusMonths(count)
        where (Fitting.Year is null || month.Year == Fitting.Year) && Fitting.Months.Values(1, 12).Contains(month.Month) &&
              (Unit is IntervalUnit.Days or IntervalUnit.Weeks || IsCounted(start, month))
        select month.ToDateOnly()).ToList();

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

        // When midnight is skipped, that is the day before. It must still be in the same week, month or year, because
        // Quartz counts from there.
        return IsInSamePeriod(beforeChange.InZone(zone).Date, firstRun.Date)
            ? beforeChange
            : (EndOfPreviousPeriod(firstRun.Date) + new LocalTime(23, 59, 59)).InZoneLeniently(zone).ToInstant();
    }

    private bool IsInSamePeriod(LocalDate first, LocalDate second) => Unit switch
    {
        IntervalUnit.Weeks => StartOfWeek(first) == StartOfWeek(second),
        IntervalUnit.Months => first.Year == second.Year && first.Month == second.Month,
        IntervalUnit.Years => first.Year == second.Year,
        _ => first == second
    };

    /// <summary>
    /// For a first run on the first day of a week, month or year. The trigger starts at the very end of the last one that
    /// counts, after all of its runs, and no earlier day of the new one exists.
    /// </summary>
    private LocalDate EndOfPreviousPeriod(LocalDate date) => Unit switch
    {
        IntervalUnit.Weeks => StartOfWeek(date).PlusWeeks(-Interval).PlusDays(6),
        IntervalUnit.Months => new LocalDate(date.Year, date.Month, 1).PlusMonths(1 - Interval).PlusDays(-1),
        IntervalUnit.Years => new LocalDate(date.Year - Interval, 12, 31),
        _ => throw new InvalidOperationException($"{Unit} always start at a time that exists.")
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
        IntervalUnit.Months => date == WithDay(date, start.Day),
        _ => date.Month == start.Month && date == WithDay(date, start.Day)
    };

    private static LocalDate WithDay(LocalDate month, int day) =>
        new(month.Year, month.Month, Math.Min(day, DateTime.DaysInMonth(month.Year, month.Month)));

    private LocalDate StartOfWeek(LocalDate date) => date.PlusDays(-(((int)date.DayOfWeek - (int)WeekStart + 7) % 7));
}
