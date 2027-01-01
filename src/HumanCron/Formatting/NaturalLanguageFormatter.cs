using HumanCron.Cron;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using HumanCron.Utilities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HumanCron.Formatting;

/// <summary>
/// Writes a <see cref="ScheduleSpec"/> as the phrase that users see: for cron that is converted back, and for the fluent builder. Uses the
/// parts of <see cref="PhraseWriter"/>, which writes the shorter phrases in messages.
/// </summary>
internal static class NaturalLanguageFormatter
{
    /// <param name="spec">The schedule</param>
    /// <returns>A phrase such as "every day at 2pm" or "every month on the 1st and 15th at 9am in january,april"</returns>
    public static string Format(ScheduleSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        var month = PhraseWriter.Months(spec);
        var day = Day(spec);
        var weekdays = PhraseWriter.Weekdays(spec);
        var start = PhraseWriter.Interval(spec);
        if (spec is { Unit: IntervalUnit.Months, Interval: 1, Month: MonthSpecifier.Single(var single) } && day is not null)
        {
            // Once a year, so it does not say "every month"
            (start, day, month) = spec switch
            {
                { DayStart: not null } => ("every day", day, month),
                { DayList: { Count: > 1 } } or { DayOfMonth: null } or { IsNearestWeekday: true } => (null, day, month),
                _ => (null, $"on {PhraseText.Month(single)} {PhraseText.Ordinal(spec.DayOfMonth.Value)}", null)
            };
        }
        else if (NamesDate(spec))
        {
            month = null;
        }

        if (weekdays is not null && spec is { Interval: 1, Unit: IntervalUnit.Days or IntervalUnit.Weeks })
        {
            start = $"every {(spec.DayPattern is null ? weekdays : weekdays[..^1])}";
            weekdays = null;
        }

        var onWeekdays = weekdays is null ? null : $"on {weekdays}";
        IReadOnlyList<string?> clauses = spec.Unit switch
        {
            IntervalUnit.Hours => [start, Hours(spec), Minutes(spec), Time(spec), day, onWeekdays, month],
            < IntervalUnit.Hours => [start, Minutes(spec), Hours(spec), Time(spec), day, onWeekdays, month],
            _ => [start, day, onWeekdays, Hours(spec), Minutes(spec), Time(spec), month]
        };

        return string.Join(' ', clauses.Append(spec.Year is { } year ? $"in year {year:0000}" : null).Where(clause => clause is not null));
    }

    /// <summary>
    /// "on january 15th"
    /// </summary>
    private static bool NamesDate(ScheduleSpec spec) =>
        spec is { DayOfMonth: not null, IsNearestWeekday: false, Month: MonthSpecifier.Single, DayStart: null } and ({ DayList: null } or { DayList.Count: 1 }) &&
        spec.Unit != IntervalUnit.Months;

    /// <summary>
    /// "on the last friday", "between the 1st and 15th", "between the 1st and 15th of each month" for a step
    /// </summary>
    private static string? Day(ScheduleSpec spec) => PhraseWriter.Day(spec) switch
    {
        null => null,
        _ when NamesDate(spec) && spec.Month is MonthSpecifier.Single(var month) => $"on {PhraseText.Month(month)} {PhraseText.Ordinal(spec.DayOfMonth!.Value)}",
        var range when spec.DayStart is not null => spec.DayStep is null || range.EndsWith("month", StringComparison.Ordinal) ? range : $"{range} of each month",
        var day => day.StartsWith("on the ", StringComparison.Ordinal) ? day : $"on the {day["on ".Length..]}"
    };

    private static string? Hours(ScheduleSpec spec) => spec switch
    {
        { HourList: { Count: > 0 } list } => $"at hours {CronFormatHelpers.CompactList(list)}",
        // "until 5pm" would leave out 5:30pm
        { HourStart: { } start, HourEnd: { } end } when PhraseRules.RunsInsideTheHour(spec) => $"between hours {start} and {end}",
        { HourStart: { } start, HourEnd: { } end, HourStep: not null } => $"between {PhraseText.Hour(start)} and {PhraseText.Hour(end)} of each day",
        { HourStart: { } start, HourEnd: { } end } => $"between hours {PhraseText.Hour(start)} and {PhraseText.Hour(end)}",
        _ => null
    };

    private static string? Minutes(ScheduleSpec spec) => spec switch
    {
        { MinuteList: { Count: > 0 } list } => $"at minutes {CronFormatHelpers.CompactList(list)}",
        { MinuteStart: { } start, MinuteEnd: { } end, MinuteStep: not null } => $"between {start} and {end} of each hour",
        { MinuteStart: { } start, MinuteEnd: { } end } => $"between minutes {start} and {end}",
        _ => null
    };

    /// <summary>
    /// "at 9am", or "at 14:30" when it is not a whole hour
    /// </summary>
    private static string? Time(ScheduleSpec spec) => spec.TimeOfDay is not { } time ? null
        : time.Minute == 0 ? $"at {PhraseText.Hour(time.Hour)}"
        : $"at {time.ToString("HH:mm", CultureInfo.InvariantCulture)}";
}
