using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HumanCron.Utilities;

/// <summary>
/// Writes single values the way the phrases read them
/// </summary>
internal static class PhraseText
{
    /// <summary>
    /// "january"
    /// </summary>
    public static string Month(int month) =>
        CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(month).ToLowerInvariant();

    /// <summary>
    /// A phrase as part of a sentence: "every 2 weeks on Monday in January"
    /// </summary>
    public static string Capitalize(string phrase) => string.Join(' ', phrase.Split(' ').Select(word =>
        string.Join(',', word.Split(',').Select(part => string.Join('-', part.Split('-').Select(name =>
            CalendarNames.Contains(name) ? char.ToUpperInvariant(name[0]) + name[1..] : name))))));

    private static readonly HashSet<string> CalendarNames =
        [.. Enumerable.Range(1, 12).Select(Month), .. Enum.GetNames<DayOfWeek>().Select(name => name.ToLowerInvariant())];

    /// <summary>
    /// "January", for sentences
    /// </summary>
    public static string MonthName(int month) => CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(month);

    /// <summary>
    /// "January", "January and April", "January, April and July"
    /// </summary>
    public static string JoinWithAnd(IReadOnlyList<string> parts) =>
        parts.Count == 1 ? parts[0] : $"{string.Join(", ", parts.SkipLast(1))} and {parts[^1]}";

    /// <summary>
    /// "january-march,july,october". Three or more months in a row become a range.
    /// </summary>
    public static string MonthList(IReadOnlyList<int> months) =>
        string.Join(",", CronFormatHelpers.CompactList(months).Split(',')
            .Select(part => string.Join("-", part.Split('-').Select(month => Month(int.Parse(month, CultureInfo.InvariantCulture))))));

    /// <summary>
    /// "12am", "9am", "5pm"
    /// </summary>
    public static string Hour(int hour) => Time(new TimeOnly(hour, 0));

    /// <summary>
    /// "9am", "9:10am", "5:00:30pm"
    /// </summary>
    public static string Time(TimeOnly time)
    {
        var hour = time.Hour % 12 == 0 ? 12 : time.Hour % 12;
        var half = time.Hour < 12 ? "am" : "pm";
        return time switch
        {
            { Second: > 0 } => $"{hour}:{time.Minute:00}:{time.Second:00}{half}",
            { Minute: > 0 } => $"{hour}:{time.Minute:00}{half}",
            _ => $"{hour}{half}"
        };
    }

    /// <summary>
    /// "1st", "2nd", "3rd", "11th"
    /// </summary>
    public static string Ordinal(int number) => number switch
    {
        11 or 12 or 13 => $"{number}th",
        _ when number % 10 == 1 => $"{number}st",
        _ when number % 10 == 2 => $"{number}nd",
        _ when number % 10 == 3 => $"{number}rd",
        _ => $"{number}th"
    };

    /// <summary>
    /// "1st", "1st and 15th", "1st, 15th, 30th"
    /// </summary>
    public static string OrdinalList(IReadOnlyList<int> numbers) =>
        string.Join(numbers.Count == 2 ? " and " : ", ", numbers.Select(Ordinal));

    /// <summary>
    /// "5 hours and 30 minutes", without a sign
    /// </summary>
    public static string Duration(TimeSpan duration)
    {
        duration = duration.Duration();
        var parts = new[] { Count((int)duration.TotalHours, "hour"), Count(duration.Minutes, "minute"), Count(duration.Seconds, "second") }
            .OfType<string>().ToList();
        return parts.Count == 3 ? $"{parts[0]}, {parts[1]} and {parts[2]}" : string.Join(" and ", parts);

        static string? Count(int number, string unit) => number switch
        {
            0 => null,
            1 => $"1 {unit}",
            _ => $"{number} {unit}s"
        };
    }

    /// <summary>
    /// "the next day", "the day before", "2 days later", "2 days before"
    /// </summary>
    public static string OtherDay(int days) => days switch
    {
        1 => "the next day",
        -1 => "the day before",
        > 1 => $"{days} days later",
        < -1 => $"{-days} days before",
        0 => "the same day"
    };
}
