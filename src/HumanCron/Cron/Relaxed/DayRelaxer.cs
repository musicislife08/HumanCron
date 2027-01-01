using HumanCron.Cron.Days;
using HumanCron.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron.Relaxed;

/// <summary>
/// Replaces days that some months do not have, and days that the scheduler has no text for
/// </summary>
internal static class DayRelaxer
{
    /// <summary>The last day that every month has</summary>
    private const int LastCommonDay = 28;

    public static RelaxedDay Relax(CronSchedule schedule, CronDialect dialect)
    {
        var occurring = ReplaceMissing(schedule, dialect);
        var fitting = Fit(occurring, schedule, dialect);
        if (fitting == schedule.Day || (schedule with { Day = fitting }).HasSameFireTimes(schedule))
        {
            return new RelaxedDay(fitting, null);
        }

        // Both can be lost: the 31st, and the promise of a weekday near it
        var missing = occurring == schedule.Day ? null : DescribeMissing(schedule, dialect);
        var unsupported = CronRenderer.UnsupportedDay(schedule.Day, dialect);
        return new RelaxedDay(fitting, (missing, unsupported) switch
        {
            (null, _) => $"{dialect.Name} cannot run on {unsupported}.",
            (_, null) => missing,
            _ => $"{missing} It also cannot run on {unsupported}."
        });
    }

    /// <summary>
    /// The rule itself when the scheduler can write it, otherwise the closest dates or weekday
    /// </summary>
    public static DayRule Fit(DayRule rule, CronSchedule schedule, CronDialect dialect)
    {
        if (CronRenderer.UnsupportedDay(rule, dialect) is null)
        {
            return rule;
        }

        return rule switch
        {
            LastDay last => On(Math.Max(1, LastDayOf(schedule) - last.DaysBefore)),
            LastDayOfWeek last when dialect.HasNthWeekday => new NthWeekday(last.Day, 4),
            NthWeekday { Nth: < 5 } nth => On(nth.Nth * 7 - 6),
            NearestWeekday nearest => On(nearest.Day),
            _ => On(LastCommonDay) // the last weekday, the last Monday and the 5th Monday
        };
    }

    /// <summary>
    /// June always ends on the 30th, so a scheduler without a last day can run that as a date. Everything else stays as it is.
    /// </summary>
    public static CronSchedule WithKnownLastDay(CronSchedule schedule, CronDialect dialect) =>
        schedule.Day is LastDay && schedule with { Day = Fit(schedule.Day, schedule, dialect) } is var dated && dated.HasSameFireTimes(schedule) ? dated : schedule;

    /// <summary>
    /// A date that a month does not have becomes its last day. Ranges simply end with the month, so they only change
    /// when they never occur in some year.
    /// </summary>
    private static DayRule ReplaceMissing(CronSchedule schedule, CronDialect dialect) => schedule.Day switch
    {
        DaysOfMonth { Days: ValueList, IsWrappedRange: false } when Missing(schedule) is { Count: > 0 } missing =>
            WithLastDay(schedule, missing, dialect),
        NearestWeekday { Day: var day } when day > ShortestMonth(schedule) && !dialect.MovesMissingDayToLastWeekday => new LastWeekday(),
        DaysOfMonth when MissesAYear(schedule) => new LastDay(0),
        LastDay when MissesAYear(schedule) => On(1),
        NthWeekday nth when MissesAYear(schedule) => new LastDayOfWeek(nth.Day),
        var rule => rule
    };

    private static DayRule WithLastDay(CronSchedule schedule, IReadOnlyList<int> missing, CronDialect dialect)
    {
        var others = schedule.Day is DaysOfMonth days ? days.Days.Values(1, 31).Except(missing).ToList() : [];
        return others switch
        {
            [] => new LastDay(0),
            _ when dialect.LastDayInList => new DaysAndLastDay(others),
            _ => new DaysOfMonth(new ValueList(others.Append(LastDayOf(schedule)).Distinct().Order().ToList()))
        };
    }

    private static IReadOnlyList<int> Missing(CronSchedule schedule) =>
        schedule.Day is DaysOfMonth days ? days.Days.Values(1, 31).Where(day => day > ShortestMonth(schedule)).ToList() : [];

    private static int ShortestMonth(CronSchedule schedule) => Lengths(schedule, 2027).Min();

    /// <summary>
    /// The last day when all months of the schedule are equally long, otherwise the 28th
    /// </summary>
    private static int LastDayOf(CronSchedule schedule) =>
        Lengths(schedule, 2027).Concat(Lengths(schedule, 2028)).Distinct().ToList() is [var length] ? length : LastCommonDay;

    private static IEnumerable<int> Lengths(CronSchedule schedule, int anyYear) =>
        schedule.Months.Values(1, 12).Select(month => DateTime.DaysInMonth(schedule.Year ?? anyYear, month));

    /// <summary>
    /// Whether there is a year in which it never runs
    /// </summary>
    public static bool MissesAYear(CronSchedule schedule)
    {
        var dates = schedule.SampleDates().Select(date => date.Year).Distinct().Count();
        return schedule.Year is null ? dates < CronSchedule.SampleYears : dates == 0;
    }

    private static string DescribeMissing(CronSchedule schedule, CronDialect dialect)
    {
        var missing = Missing(schedule);
        var name = schedule.Day switch
        {
            LastDay last => $"{PhraseText.Ordinal(last.DaysBefore + 1)} to last day",
            NthWeekday nth => $"{PhraseText.Ordinal(nth.Nth)} {nth.Day}",
            NearestWeekday nearest => PhraseText.Ordinal(nearest.Day),
            DaysOfMonth { Days: var days } when missing.Count == 0 => PhraseText.Ordinal(days.Values(1, 31)[0]),
            _ => PhraseText.JoinWithAnd(missing.Select(PhraseText.Ordinal).ToList())
        };
        var onlyMissing = missing.Count > 0 ? schedule with { Day = new DaysOfMonth(new ValueList(missing)) } : schedule;
        var months = PhraseText.JoinWithAnd(schedule.Months.Values(1, 12).Select(PhraseText.MonthName).ToList());

        return !onlyMissing.SampleDates().Any() ? $"There is no {name} in {months}, so {dialect.Name} would never run then."
            : MissesAYear(onlyMissing) && schedule.Months.Values(1, 12).Count > 1
                ? $"{dialect.Name} would skip the months without a {name}, which can be all of {months} in some years."
            : MissesAYear(onlyMissing) ? $"{dialect.Name} would skip the years without a {name} in {months}."
            : $"{dialect.Name} would skip the months without a {name}.";
    }

    private static DaysOfMonth On(int day) => new(new ValueList([day]));
}
