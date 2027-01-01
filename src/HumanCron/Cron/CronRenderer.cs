using HumanCron.Cron.Days;
using HumanCron.Models;
using HumanCron.Utilities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Writes a schedule as the cron text of one scheduler, in the plainest form that means exactly the same
/// </summary>
internal static class CronRenderer
{
    public static ParseResult<string> Render(CronSchedule schedule, CronDialect dialect)
    {
        if (FindUnsupportedPart(schedule, dialect) is { } problem)
        {
            return new ParseResult<string>.Error(problem, ParseErrorReason.NotSupportedByTarget);
        }

        var writesSeconds = dialect.Seconds == SecondsField.Required ||
                            (dialect.Seconds == SecondsField.Optional && !RunsOnTheFullMinute(schedule));
        string?[] fields =
        [
            writesSeconds ? Field(schedule.Seconds, 0, 59) : null,
            Field(schedule.Minutes, 0, 59),
            Field(schedule.Hours, 0, 23),
            DayOfMonth(schedule.Day, dialect),
            Field(schedule.Months, 1, 12),
            DayOfWeek(schedule.Day, dialect),
            schedule.Year?.ToString("0000", CultureInfo.InvariantCulture)
        ];

        return new ParseResult<string>.Success(string.Join(' ', fields.Where(field => field is not null)));
    }

    /// <summary>
    /// A message about the first part this scheduler cannot express, or null when it can express everything
    /// </summary>
    public static string? FindUnsupportedPart(CronSchedule schedule, CronDialect dialect)
    {
        if (dialect.Seconds == SecondsField.None && !RunsOnTheFullMinute(schedule))
        {
            return $"{dialect.Name} cannot use seconds. It can only start a job on the full minute.";
        }

        if (UnsupportedDay(schedule.Day, dialect) is { } day)
        {
            var weekdays = dialect.HasNthWeekday ? "every Friday or the 1st Friday of the month" : "every Friday";
            return $"{dialect.Name} cannot run on {day}. It only knows dates, such as the 15th, and weekdays, such as {weekdays}.";
        }

        return !dialect.HasYear && schedule.Year is { } year
            ? $"{dialect.Name} cannot run only in the year {year}. It has no years, so every schedule repeats each year."
            : null;
    }

    private static bool RunsOnTheFullMinute(CronSchedule schedule) => schedule.Seconds.Values(0, 59) is [0];

    /// <summary>
    /// The name of a day that this scheduler has no text for, or null when it has one
    /// </summary>
    public static string? UnsupportedDay(DayRule rule, CronDialect dialect) => rule switch
    {
        EitherDay or BothDays => "days that are chosen in two ways at the same time", // HumanCron reads these, but no phrase leads to them
        WeekdaysInWeeks or WeekdaysOnDates when !dialect.BothDayFieldsMatch => "a weekday and a date at the same time",
        DaysAndLastDay when !dialect.LastDayInList => "the last day of the month together with other days",
        _ when dialect.HasSpecialDays => null,
        LastDay { DaysBefore: 0 } => "the last day of the month",
        LastDay last => $"the {PhraseText.Ordinal(last.DaysBefore + 1)} to last day of the month",
        LastWeekday => "the last weekday of the month",
        LastDayOfWeek last => $"the last {last.Day} of the month",
        NearestWeekday nearest => $"the weekday nearest the {PhraseText.Ordinal(nearest.Day)}",
        NthWeekday nth when !dialect.HasNthWeekday => $"the {PhraseText.Ordinal(nth.Nth)} {nth.Day} of the month",
        _ => null
    };

    private static string Field(CronField field, int min, int max)
    {
        var values = field.Values(min, max);
        return field switch
        {
            AnyValue => "*",
            _ when values.Count == 1 => $"{values[0]}",
            Step { End: null, Interval: 1 } step when step.Start == min => "*",
            Step { End: null } step when step.Start == min => $"*/{step.Interval}",
            Step { End: { } end, Interval: > 1 } step => $"{step.Start}-{end}/{step.Interval}",
            _ => CronFormatHelpers.CompactList(values)
        };
    }

    private static string DayOfMonth(DayRule rule, CronDialect dialect) => rule switch
    {
        EveryDay => "*",
        DaysOfMonth days => Field(days.Days, 1, 31),
        LastDay { DaysBefore: 0 } => "L",
        LastDay last => $"L-{last.DaysBefore}",
        DaysAndLastDay days => $"{CronFormatHelpers.CompactList(days.Days)},L",
        WeekdaysInWeeks weeks => CronFormatHelpers.CompactList(weeks.DaysOfMonth),
        WeekdaysOnDates both => Field(both.Dates.Days, 1, 31),
        LastWeekday => "LW",
        NearestWeekday nearest => $"{nearest.Day}W",
        // The 2nd Monday is the Monday between the 8th and the 14th
        NthWeekday nth when !dialect.HasSpecialDays => $"{nth.Nth * 7 - 6}-{Math.Min(nth.Nth * 7, 31)}",
        DaysOfWeek or NthWeekday or LastDayOfWeek => Unused(dialect),
        _ => throw new InvalidOperationException($"Unknown day rule: {rule.GetType().Name}")
    };

    private static string DayOfWeek(DayRule rule, CronDialect dialect) => rule switch
    {
        DaysOfWeek weekdays => WeekdayList(weekdays.Days, dialect),
        WeekdaysInWeeks weeks => WeekdayList(weeks.Days, dialect),
        WeekdaysOnDates both => WeekdayList(both.Weekdays, dialect),
        NthWeekday nth => Weekday(nth.Day, dialect) + (dialect.HasSpecialDays ? $"#{nth.Nth}" : ""),
        LastDayOfWeek last => $"{Weekday(last.Day, dialect)}L",
        _ => Unused(dialect)
    };

    private static string Unused(CronDialect dialect) => dialect.UsesQuestionMark ? "?" : "*";

    private static string WeekdayList(IReadOnlyList<DayOfWeek> days, CronDialect dialect)
    {
        var numbers = CronFormatHelpers.CompactList(days.Select(day => (int)day).Distinct().Order().ToList());
        return string.Concat(numbers.Select(character =>
            char.IsAsciiDigit(character) ? Weekday((DayOfWeek)(character - '0'), dialect) : $"{character}"));
    }

    private static string Weekday(DayOfWeek day, CronDialect dialect) => dialect.Weekdays switch
    {
        WeekdayStyle.SundayIsZero => $"{(int)day}",
        WeekdayStyle.QuartzNames => day.ToString()[..3].ToUpperInvariant(),
        _ => throw new InvalidOperationException($"Unknown weekday style: {dialect.Weekdays}")
    };
}
