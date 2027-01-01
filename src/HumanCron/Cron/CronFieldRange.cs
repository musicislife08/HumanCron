using System.Collections.Generic;

namespace HumanCron.Cron;

/// <summary>
/// One field of cron text: what it is called, which numbers it takes and which names stand for them
/// </summary>
/// <param name="Name">The name for messages, such as "Minute"</param>
/// <param name="Min">The smallest number</param>
/// <param name="Max">The largest number. 7 for weekdays where both 0 and 7 are Sunday.</param>
/// <param name="Count">How many different values there are: 60 minutes, 7 weekdays</param>
/// <param name="Names">Full names in lowercase, where the first one stands for <paramref name="Min"/>. Empty when there are none.</param>
internal sealed record CronFieldRange(string Name, int Min, int Max, int Count, IReadOnlyList<string> Names)
{
    private static readonly string[] MonthNames =
    [
        "january", "february", "march", "april", "may", "june", "july", "august", "september", "october", "november", "december"
    ];

    private static readonly string[] WeekdayNames = ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"];

    public static readonly CronFieldRange Second = new("Second", 0, 59, 60, []);
    public static readonly CronFieldRange Minute = new("Minute", 0, 59, 60, []);
    public static readonly CronFieldRange Hour = new("Hour", 0, 23, 24, []);
    public static readonly CronFieldRange DayOfMonth = new("Day of month", 1, 31, 31, []);
    public static readonly CronFieldRange Month = new("Month", 1, 12, 12, MonthNames);

    /// <summary>Quartz checks how far ahead a year can be before HumanCron sees the text</summary>
    public static readonly CronFieldRange Year = new("Year", 1970, 9999, 9999 - 1970 + 1, []);

    public static CronFieldRange Weekday(int sunday, int last) => new("Day-of-week", sunday, last, WeekdayNames.Length, WeekdayNames);
}
