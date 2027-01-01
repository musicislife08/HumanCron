using HumanCron.Models.Internal;
using HumanCron.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Writes a <see cref="ScheduleSpec"/> as a phrase for messages. Writes every part that phrases have words for.
/// </summary>
internal static class PhraseWriter
{
    public static string Write(ScheduleSpec spec)
    {
        var day = Day(spec);
        var weekdays = Weekdays(spec);
        var month = NamesDate(spec) ? null : Months(spec);

        // "every 2 hours between hours 9 and 17 on monday": a range belongs next to the interval that steps through it
        List<string?> clauses = spec switch
        {
            { Unit: IntervalUnit.Weeks, Interval: 1 } when weekdays is not null =>
                [$"every {(spec.DayPattern is null ? weekdays : weekdays[..^1])}", day, month, Hours(spec), Minutes(spec)],
            { Unit: IntervalUnit.Minutes } => [Interval(spec), Minutes(spec), Hours(spec), day, On(weekdays), month],
            { Unit: IntervalUnit.Hours } => [Interval(spec), Hours(spec), Minutes(spec), day, On(weekdays), month],
            _ => [Interval(spec), day, On(weekdays), month, Hours(spec), Minutes(spec)]
        };
        clauses.Add(Time(spec));
        clauses.Add(spec.Year is { } year ? $"in year {year:0000}" : null);

        return string.Join(' ', clauses.Where(clause => clause is not null));
    }

    /// <summary>
    /// "every day", "every 2 weeks"
    /// </summary>
    public static string Interval(ScheduleSpec spec)
    {
        var unit = spec.Unit.ToString().ToLowerInvariant();
        return spec.Interval == 1 ? $"every {unit[..^1]}" : $"every {spec.Interval} {unit}";
    }

    /// <summary>
    /// What limits an interval shorter than a day: "on monday in january", or null when nothing does.
    /// The time is not a limit, because such an interval starts counting there.
    /// </summary>
    public static string? Limits(ScheduleSpec spec)
    {
        var limits = Write(spec with { TimeOfDay = null })[Interval(spec).Length..].Trim();
        return limits == "" ? null : limits;
    }

    /// <summary>
    /// "monday", "weekdays", "monday,friday", or null when no weekday is chosen
    /// </summary>
    public static string? Weekdays(ScheduleSpec spec) => spec switch
    {
        { DayPattern: { } pattern } => pattern == DayPattern.Weekdays ? "weekdays" : "weekends",
        { DayOfWeekList: { Count: > 0 } list } => string.Join(",", list.Select(Name)),
        { DayOfWeekStart: { } start, DayOfWeekEnd: { } end } => $"{Name(start)}-{Name(end)}",
        { DayOfWeek: { } day, IsLastDayOfWeek: false, NthOccurrence: null } => Name(day),
        _ => null
    };

    /// <summary>
    /// "on the 15th", "on last friday", "between the 1st and 15th", or null when no day of the month is chosen
    /// </summary>
    public static string? Day(ScheduleSpec spec) => spec switch
    {
        { IsLastDay: true } => spec.IsNearestWeekday ? "on last weekday" : "on last day",
        { LastDayOffset: { } offset } => offset == 1 ? "on day before last" : $"on {PhraseText.Ordinal(offset + 1)} to last day",
        { IsLastDayOfWeek: true, DayOfWeek: { } day } => $"on last {Name(day)}",
        { NthOccurrence: { } nth, DayOfWeek: { } day } => $"on {PhraseText.Ordinal(nth)} {Name(day)}",
        { DayStart: { } start, DayEnd: { } end } =>
            $"between the {PhraseText.Ordinal(start)} and {PhraseText.Ordinal(end)}" +
            (spec is { DayStep: not null, Month: MonthSpecifier.None } ? " of each month" : ""),
        { DayList: { Count: > 0 } list } => $"on the {DayList(list)}",
        { DayOfMonth: { } day, IsNearestWeekday: true } => $"on weekday nearest the {PhraseText.Ordinal(day)}",
        { DayOfMonth: { } day, Month: MonthSpecifier.Single(var month) } when NamesDate(spec) =>
            $"on {PhraseText.Month(month)} {PhraseText.Ordinal(day)}",
        { DayOfMonth: { } day } => $"on the {PhraseText.Ordinal(day)}",
        _ => null
    };

    /// <summary>
    /// "in january,april", "between june and august", or null when no month is chosen
    /// </summary>
    public static string? Months(ScheduleSpec spec) => spec.Month switch
    {
        MonthSpecifier.Single(var month) => $"in {PhraseText.Month(month)}",
        MonthSpecifier.Range(var start, var end) => $"between {PhraseText.Month(start)} and {PhraseText.Month(end)}",
        MonthSpecifier.List(var months) => $"in {PhraseText.MonthList(months)}",
        _ => null
    };

    /// <summary>
    /// "at 9am", "at 9:10am", or null when no time is chosen
    /// </summary>
    public static string? Time(ScheduleSpec spec) =>
        spec.TimeOfDay is { } time ? $"at {PhraseText.Time(time)}" : null;

    private static string? Hours(ScheduleSpec spec) => spec switch
    {
        { HourList: { Count: > 0 } list } => $"at hours {CronFormatHelpers.CompactList(list)}",
        { HourStart: { } start, HourEnd: { } end } => $"between hours {start} and {end}",
        _ => null
    };

    private static string? Minutes(ScheduleSpec spec) => spec switch
    {
        { MinuteList: { Count: > 0 } list } => $"at minutes {CronFormatHelpers.CompactList(list)}",
        { MinuteStart: { } start, MinuteEnd: { } end } => spec.Unit == IntervalUnit.Minutes
            ? $"between {start} and {end} of each hour"
            : $"between minutes {start} and {end}",
        _ => null
    };

    /// <summary>
    /// "on january 1st" is one clause, and the only way to name a day for intervals shorter than a month
    /// </summary>
    private static bool NamesDate(ScheduleSpec spec) =>
        spec is { DayOfMonth: not null, IsNearestWeekday: false, DayList: null, DayStart: null, Month: MonthSpecifier.Single } &&
        spec.Unit != IntervalUnit.Months;

    private static string DayList(IReadOnlyList<int> days)
    {
        var compact = CronFormatHelpers.CompactList(days);
        return compact.Contains('-') ? compact : PhraseText.OrdinalList(days);
    }

    private static string? On(string? weekdays) => weekdays is null ? null : $"on {weekdays}";

    private static string Name(DayOfWeek day) => day.ToString().ToLowerInvariant();
}
