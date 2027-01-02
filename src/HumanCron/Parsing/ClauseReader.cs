using HumanCron.Models;
using HumanCron.Models.Internal;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace HumanCron.Parsing;

/// <summary>
/// Reads the values of one matched clause into the schedule. Values out of range are refused, never skipped.
/// </summary>
internal static class ClauseReader
{
    private const int LargestInterval = 1000;

    public static ParseResult<ScheduleSpec> Interval(Match match, ScheduleSpec spec)
    {
        var interval = 1;
        if (match.Groups["count"] is { Success: true } count)
        {
            if (!TryReadNumber(count.Value, out interval))
            {
                return Refuse($"Invalid interval number: {MessageText.Shorten(count.Value)}. Maximum allowed is {LargestInterval}.");
            }

            switch (interval)
            {
                case 0:
                    return Refuse("Interval must be a positive number (1 or greater), got: 0");
                case > LargestInterval:
                    return Refuse($"Interval too large: {interval}. Maximum allowed is {LargestInterval}.");
            }
        }

        var unit = match.Groups["unit"].Value switch
        {
            "second" => IntervalUnit.Seconds,
            "minute" => IntervalUnit.Minutes,
            "hour" => IntervalUnit.Hours,
            "day" => IntervalUnit.Days,
            "week" => IntervalUnit.Weeks,
            "month" => IntervalUnit.Months,
            "year" => IntervalUnit.Years,
            var other => throw new InvalidOperationException($"Unknown unit: {other}")
        };

        return Accept(spec with { Interval = interval, Unit = unit });
    }

    public static ParseResult<ScheduleSpec> WeekdayList(Match match, ScheduleSpec spec) =>
        Accept(spec with
        {
            DayOfWeekList = match.Groups["days"].Value
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(day => CalendarNames.ReadWeekday(day))
                .ToList()
        });

    public static ParseResult<ScheduleSpec> WeekdayRange(Match match, ScheduleSpec spec) =>
        Accept(spec with
        {
            DayOfWeekStart = CalendarNames.ReadWeekday(match.Groups["from"].Value),
            DayOfWeekEnd = CalendarNames.ReadWeekday(match.Groups["to"].Value)
        });

    public static ParseResult<ScheduleSpec> Weekday(Match match, ScheduleSpec spec) =>
        Accept(match.Groups["day"].Value switch
        {
            "weekday" or "weekdays" => spec with { DayPattern = DayPattern.Weekdays },
            "weekend" or "weekends" => spec with { DayPattern = DayPattern.Weekends },
            var day => spec with { DayOfWeek = CalendarNames.ReadWeekday(day) }
        });

    public static ParseResult<ScheduleSpec> BetweenWeekdays(Match match, ScheduleSpec spec)
    {
        var from = match.Groups["from"].Value;
        var to = match.Groups["to"].Value;

        return CalendarNames.ReadWeekday(from) switch
        {
            DayOfWeek.Monday when CalendarNames.ReadWeekday(to) == DayOfWeek.Friday =>
                Accept(spec with { DayPattern = DayPattern.Weekdays }),
            DayOfWeek.Saturday when CalendarNames.ReadWeekday(to) == DayOfWeek.Sunday =>
                Accept(spec with { DayPattern = DayPattern.Weekends }),
            _ => Refuse(
                "Day ranges other than 'between monday and friday' (weekdays) or 'between saturday and sunday' (weekends) " +
                $"are not yet supported. Found: {from} to {to}. Try using compact notation instead: 'every {from}-{to}'")
        };
    }

    public static ParseResult<ScheduleSpec> TimeOfDay(Match match, ScheduleSpec spec)
    {
        if (match.Groups["name"] is { Success: true } name)
        {
            return Accept(spec with { TimeOfDay = new TimeOnly(name.Value == "noon" ? 12 : 0, 0) });
        }

        var hourResult = ReadHour(match.Groups["hour"].Value, match.Groups["half"]);
        if (hourResult is not ParseResult<int>.Success(var hour))
        {
            return PassOn(hourResult);
        }

        var minute = 0;
        if (match.Groups["minute"] is { Success: true } minuteText &&
            (!TryReadNumber(minuteText.Value, out minute) || minute > 59))
        {
            return Refuse($"Invalid minutes: {minuteText.Value} (must be 0-59)");
        }

        return Accept(spec with { TimeOfDay = new TimeOnly(hour, minute) });
    }

    public static ParseResult<ScheduleSpec> MinuteList(Match match, ScheduleSpec spec)
    {
        var minutes = ReadList(match.Groups["list"].Value, 0, 59, "Minutes");
        return minutes is ParseResult<IReadOnlyList<int>>.Success(var values)
            ? Accept(spec with { MinuteList = Sort(values) })
            : PassOn(minutes);
    }

    public static ParseResult<ScheduleSpec> MinuteRange(Match match, ScheduleSpec spec)
    {
        var from = ReadValue(match.Groups["from"].Value, 0, 59, "Minutes");
        var to = ReadValue(match.Groups["to"].Value, 0, 59, "Minutes");

        return (from, to) switch
        {
            (ParseResult<int>.Success(var start), ParseResult<int>.Success(var end)) =>
                Accept(spec with { MinuteStart = start, MinuteEnd = end }),
            (ParseResult<int>.Error, _) => PassOn(from),
            _ => PassOn(to)
        };
    }

    public static ParseResult<ScheduleSpec> HourList(Match match, ScheduleSpec spec)
    {
        var hours = ReadList(match.Groups["list"].Value, 0, 23, "Hours");
        return hours is ParseResult<IReadOnlyList<int>>.Success(var values)
            ? Accept(spec with { HourList = Sort(values) })
            : PassOn(hours);
    }

    public static ParseResult<ScheduleSpec> HourRange(Match match, ScheduleSpec spec)
    {
        var from = ReadHour(match.Groups["from"].Value, match.Groups["fromHalf"]);
        var to = ReadHour(match.Groups["to"].Value, match.Groups["toHalf"]);

        return (from, to) switch
        {
            (ParseResult<int>.Success(var start), ParseResult<int>.Success(var end)) =>
                Accept(spec with { HourStart = start, HourEnd = end }),
            (ParseResult<int>.Error, _) => PassOn(from),
            _ => PassOn(to)
        };
    }

    public static ParseResult<ScheduleSpec> DayRange(Match match, ScheduleSpec spec)
    {
        var from = ReadDay(match.Groups["from"].Value);
        var to = ReadDay(match.Groups["to"].Value);

        return (from, to) switch
        {
            (ParseResult<int>.Success(var start), ParseResult<int>.Success(var end)) =>
                Accept(spec with { DayStart = start, DayEnd = end }),
            (ParseResult<int>.Error, _) => PassOn(from),
            _ => PassOn(to)
        };
    }

    public static ParseResult<ScheduleSpec> DayOfMonth(Match match, ScheduleSpec spec)
    {
        var result = ReadDay(match.Groups["day"].Value);
        return result is ParseResult<int>.Success(var day) ? Accept(spec with { DayOfMonth = day }) : PassOn(result);
    }

    /// <summary>
    /// "on the 1st and 15th". DayOfMonth is also set, to the first day written, because the Quartz start
    /// time and the formatter use it.
    /// </summary>
    public static ParseResult<ScheduleSpec> DayList(Match match, ScheduleSpec spec)
    {
        var list = match.Groups["list"].Value.Replace("and ", ",", StringComparison.Ordinal);
        var result = ReadList(list, 1, 31, "Days of the month");
        return result is ParseResult<IReadOnlyList<int>>.Success(var days)
            ? Accept(spec with { DayList = Sort(days), DayOfMonth = days[0] })
            : PassOn(result);
    }

    public static ParseResult<ScheduleSpec> LastWeekday(Match match, ScheduleSpec spec) =>
        Accept(spec with { IsLastDay = true, IsNearestWeekday = true });

    public static ParseResult<ScheduleSpec> LastDay(Match match, ScheduleSpec spec) =>
        Accept(spec with { IsLastDay = true });

    public static ParseResult<ScheduleSpec> DayBeforeLast(Match match, ScheduleSpec spec) =>
        Accept(spec with { LastDayOffset = 1 });

    /// <summary>
    /// "3rd to last day" counts the last day as the 1st, so it is 2 days before the last day
    /// </summary>
    public static ParseResult<ScheduleSpec> NthToLastDay(Match match, ScheduleSpec spec)
    {
        var result = ReadDay(match.Groups["nth"].Value);
        return result switch
        {
            ParseResult<int>.Success(1) => LastDay(match, spec),
            ParseResult<int>.Success(var nth) => Accept(spec with { LastDayOffset = nth - 1 }),
            _ => PassOn(result)
        };
    }

    public static ParseResult<ScheduleSpec> LastDayOfWeek(Match match, ScheduleSpec spec) =>
        Accept(spec with { IsLastDayOfWeek = true, DayOfWeek = CalendarNames.ReadWeekday(match.Groups["day"].Value) });

    public static ParseResult<ScheduleSpec> NthDayOfWeek(Match match, ScheduleSpec spec)
    {
        var nthText = match.Groups["nth"].Value;
        if (!TryReadNumber(nthText, out var nth) || nth is < 1 or > 5)
        {
            return Refuse($"A month has a 1st to 5th {match.Groups["day"].Value}, got: {MessageText.Shorten(nthText)}");
        }

        return Accept(spec with { NthOccurrence = nth, DayOfWeek = CalendarNames.ReadWeekday(match.Groups["day"].Value) });
    }

    public static ParseResult<ScheduleSpec> NearestWeekday(Match match, ScheduleSpec spec) =>
        DayOfMonth(match, spec with { IsNearestWeekday = true });

    public static ParseResult<ScheduleSpec> MonthAndDay(Match match, ScheduleSpec spec) =>
        DayOfMonth(match, spec with { Month = new MonthSpecifier.Single(CalendarNames.Months[match.Groups["month"].Value]) });

    public static ParseResult<ScheduleSpec> InMonths(Match match, ScheduleSpec spec)
    {
        var list = match.Groups["list"].Value;
        if (CalendarNames.Months.TryGetValue(list, out var single))
        {
            return Accept(spec with { Month = new MonthSpecifier.Single(single) });
        }

        SortedSet<int> months = [];
        foreach (var part in list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var ends = part.Split('-', StringSplitOptions.TrimEntries);
            var start = CalendarNames.Months[ends[0]];
            var end = CalendarNames.Months[ends[^1]];
            if (ends.Length > 2 || start > end)
            {
                return Refuse($"Invalid month range: \"{MessageText.Shorten(part)}\". Write the earlier month first, like \"in january-march\"");
            }

            months.UnionWith(Enumerable.Range(start, end - start + 1));
        }

        return months.Count > 1
            ? Accept(spec with { Month = new MonthSpecifier.List(months.ToList()) })
            : Refuse("Month list must contain at least 2 different months");
    }

    public static ParseResult<ScheduleSpec> BetweenMonths(Match match, ScheduleSpec spec)
    {
        var from = match.Groups["from"].Value;
        var to = match.Groups["to"].Value;
        var start = CalendarNames.Months[from];
        var end = CalendarNames.Months[to];

        return start < end
            ? Accept(spec with { Month = new MonthSpecifier.Range(start, end) })
            : Refuse($"Month range start ({from}) must be before end ({to})");
    }

    public static ParseResult<ScheduleSpec> Year(Match match, ScheduleSpec spec) =>
        TryReadNumber(match.Groups["year"].Value, out var year)
            ? Accept(spec with { Year = year })
            : Refuse($"Invalid year: {match.Groups["year"].Value}");

    /// <summary>
    /// Read "0,15,30" or "1st-4th,8th" into values, in the order they were written
    /// </summary>
    private static ParseResult<IReadOnlyList<int>> ReadList(string list, int min, int max, string name)
    {
        List<int> values = [];
        foreach (var part in list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var ends = part.Split('-').Select(WithoutSuffix).ToList();
            if (!TryReadNumber(ends[0], out var start) || !TryReadNumber(ends[^1], out var end) ||
                start < min || end > max || start > max)
            {
                return new ParseResult<IReadOnlyList<int>>.Error(
                    $"{name} must be {min}-{max}, got: {MessageText.Shorten(part)}", ParseErrorReason.NotUnderstood);
            }

            if (start > end)
            {
                return new ParseResult<IReadOnlyList<int>>.Error(
                    $"Invalid range: {part}. Write the lower number first", ParseErrorReason.NotUnderstood);
            }

            values.AddRange(Enumerable.Range(start, end - start + 1));
        }

        return new ParseResult<IReadOnlyList<int>>.Success(values);
    }

    private static IReadOnlyList<int> Sort(IReadOnlyList<int> values) => values.Distinct().Order().ToList();

    private static ParseResult<int> ReadDay(string text) => ReadValue(WithoutSuffix(text), 1, 31, "Day of month");

    private static ParseResult<int> ReadValue(string text, int min, int max, string name) =>
        TryReadNumber(text, out var value) && value >= min && value <= max
            ? new ParseResult<int>.Success(value)
            : new ParseResult<int>.Error($"{name} must be {min}-{max}, got: {MessageText.Shorten(text)}", ParseErrorReason.NotUnderstood);

    /// <summary>
    /// Read an hour with an optional am or pm: "9" is 9, "9pm" is 21, "12am" is 0
    /// </summary>
    private static ParseResult<int> ReadHour(string text, Group half)
    {
        if (!half.Success)
        {
            return TryReadNumber(text, out var hour) && hour <= 23
                ? new ParseResult<int>.Success(hour)
                : new ParseResult<int>.Error(
                    $"Invalid hour for 24-hour format: {MessageText.Shorten(text)} (must be 0-23)", ParseErrorReason.NotUnderstood);
        }

        return TryReadNumber(text, out var halfDayHour) && halfDayHour is >= 1 and <= 12
            ? new ParseResult<int>.Success(halfDayHour % 12 + (half.Value == "pm" ? 12 : 0))
            : new ParseResult<int>.Error(
                $"Invalid hour for 12-hour format: {MessageText.Shorten(text)} (must be 1-12)", ParseErrorReason.NotUnderstood);
    }

    private static string WithoutSuffix(string text) => text.TrimEnd('s', 't', 'n', 'd', 'r', 'h', ' ');

    private static bool TryReadNumber(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    private static ParseResult<ScheduleSpec> Accept(ScheduleSpec spec) => new ParseResult<ScheduleSpec>.Success(spec);

    private static ParseResult<ScheduleSpec> Refuse(string message) =>
        new ParseResult<ScheduleSpec>.Error(message, ParseErrorReason.NotUnderstood);

    private static ParseResult<ScheduleSpec> PassOn<T>(ParseResult<T> result) =>
        result is ParseResult<T>.Error error
            ? new ParseResult<ScheduleSpec>.Error(error.Message, error.Reason, error.Exception)
            : throw new InvalidOperationException("Only an error can be passed on");
}
