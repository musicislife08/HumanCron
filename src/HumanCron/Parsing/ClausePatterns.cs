using System.Text.RegularExpressions;

namespace HumanCron.Parsing;

/// <summary>
/// The vocabulary. Every pattern describes one whole clause, starts at the current position and ends
/// where the clause ends. The text is lowercase and its words are separated by single spaces.
/// </summary>
internal static partial class ClausePatterns
{
    internal const string Month =
        "(?:january|february|march|april|may|june|july|august|september|october|november|december|jan|feb|mar|apr|jun|jul|aug|sep|oct|nov|dec)";

    internal const string Weekday =
        "(?:monday|tuesday|wednesday|thursday|friday|saturday|sunday|mon|tue|wed|thur|thu|fri|sat|sun)s?";

    /// <summary>"15", "15th"</summary>
    internal const string Day = $"[0-9]+(?:{Suffix})?";

    private const string Suffix = " ?(?:st|nd|rd|th)";

    /// <summary>"0,15,30", "9-12,14"</summary>
    internal const string NumberList = $"[0-9]+(?:-[0-9]+)?(?:{Comma}[0-9]+(?:-[0-9]+)?)*";

    /// <summary>
    /// The end of a clause: the end of the phrase, a space or a comma. After a comma without a space a new
    /// clause must begin, so that "on 1,15" is not read as "on 1".
    /// </summary>
    internal const string End = $"(?=$| |,(?:$|[ ,]|{ClauseStart}))";

    private const string ClauseStart =
        $"(?:(?:every|on|at|in|between|the|last|day before|weekday nearest) |[0-9]+{Suffix} (?:to last |{Weekday}))";

    /// <summary>Between the values of a list. Repeated commas and spaces carry no meaning.</summary>
    private const string Comma = " ?,[ ,]*";

    private const string OfMonth = " of (?:each |every |the )?months?";

    [GeneratedRegex($@"\Gevery (?:(?<count>[0-9]+) ?)?(?<unit>second|minute|hour|day|week|month|year)s?{End}")]
    public static partial Regex Interval();

    [GeneratedRegex($@"\Gevery (?<days>{Weekday}(?:{Comma}{Weekday})+){End}")]
    public static partial Regex EveryWeekdayList();

    [GeneratedRegex($@"\Gevery (?<from>{Weekday}) ?- ?(?<to>{Weekday}){End}")]
    public static partial Regex EveryWeekdayRange();

    [GeneratedRegex($@"\Gevery (?<day>{Weekday}|weekdays?|weekends?){End}")]
    public static partial Regex EveryWeekday();

    [GeneratedRegex($@"\Gon (?<days>{Weekday}(?:{Comma}{Weekday})+){End}")]
    public static partial Regex OnWeekdayList();

    [GeneratedRegex($@"\Gon (?<from>{Weekday}) ?- ?(?<to>{Weekday}){End}")]
    public static partial Regex OnWeekdayRange();

    [GeneratedRegex($@"\Gon (?<day>{Weekday}|weekdays?|weekends?){End}")]
    public static partial Regex OnWeekday();

    [GeneratedRegex($@"\Gbetween (?<from>{Weekday}) and (?<to>{Weekday}){End}")]
    public static partial Regex BetweenWeekdays();

    [GeneratedRegex($@"\Gat (?:(?<name>noon|midnight)|(?<hour>[0-9]{{1,2}})(?::(?<minute>[0-9]{{2}}))?(?: ?(?<half>am|pm))?){End}")]
    public static partial Regex TimeOfDay();

    [GeneratedRegex($@"\Gat minutes (?<list>{NumberList}){End}")]
    public static partial Regex MinuteList();

    [GeneratedRegex($@"\Gbetween minutes (?<from>[0-9]+) and (?<to>[0-9]+){End}")]
    public static partial Regex MinuteRange();

    [GeneratedRegex($@"\Gbetween (?<from>[0-9]+) and (?<to>[0-9]+) of each hours?{End}")]
    public static partial Regex MinutesOfEachHour();

    [GeneratedRegex($@"\Gat hours (?<list>{NumberList}){End}")]
    public static partial Regex HourList();

    [GeneratedRegex($@"\Gbetween hours (?<from>[0-9]+)(?: ?(?<fromHalf>am|pm))? and (?<to>[0-9]+)(?: ?(?<toHalf>am|pm))?{End}")]
    public static partial Regex HourRange();

    [GeneratedRegex($@"\Gbetween (?<from>[0-9]+) ?(?<fromHalf>am|pm) and (?<to>[0-9]+) ?(?<toHalf>am|pm){End}")]
    public static partial Regex ClockWindow();

    [GeneratedRegex($@"\Gbetween (?<from>[0-9]+)(?: ?(?<fromHalf>am|pm))? and (?<to>[0-9]+)(?: ?(?<toHalf>am|pm))? of each days?{End}")]
    public static partial Regex ClockWindowOfEachDay();

    [GeneratedRegex($@"\Gbetween (?:the )?(?<from>[0-9]+){Suffix} and (?:the )?(?<to>[0-9]+){Suffix}{End}")]
    public static partial Regex DayRange();

    [GeneratedRegex($@"\Gbetween (?:the )?(?<from>[0-9]+)(?:{Suffix})? and (?:the )?(?<to>[0-9]+)(?:{Suffix})?{OfMonth}{End}")]
    public static partial Regex DayRangeOfMonth();

    [GeneratedRegex($@"\Gon (?<day>{Day})(?:{OfMonth})?{End}")]
    public static partial Regex DayOfMonth();

    [GeneratedRegex($@"\Gon the (?<list>{Day}(?:-{Day})?(?:(?:{Comma}(?:and )?| and ){Day}(?:-{Day})?)*)(?:{OfMonth})?{End}")]
    public static partial Regex DayList();

    [GeneratedRegex($@"\G(?:on )?(?:the )?last weekdays?(?:{OfMonth})?{End}")]
    public static partial Regex LastWeekday();

    [GeneratedRegex($@"\G(?:on )?(?:the )?last days?(?:{OfMonth})?{End}")]
    public static partial Regex LastDay();

    [GeneratedRegex($@"\G(?:on )?(?:the )?day before (?:the )?last(?: days?)?(?:{OfMonth})?{End}")]
    public static partial Regex DayBeforeLast();

    [GeneratedRegex($@"\G(?:on )?(?:the )?(?<nth>[0-9]+){Suffix} to last days?(?:{OfMonth})?{End}")]
    public static partial Regex NthToLastDay();

    [GeneratedRegex($@"\G(?:on )?(?:the )?last (?<day>{Weekday})(?:{OfMonth})?{End}")]
    public static partial Regex LastDayOfWeek();

    [GeneratedRegex($@"\G(?:on )?(?:the )?(?<nth>[0-9]+){Suffix} (?<day>{Weekday})(?:{OfMonth})?{End}")]
    public static partial Regex NthDayOfWeek();

    [GeneratedRegex($@"\G(?:on )?(?:the )?weekday nearest (?:the )?(?<day>{Day})(?:{OfMonth})?{End}")]
    public static partial Regex NearestWeekday();

    [GeneratedRegex($@"\Gon (?<month>{Month}) (?<day>{Day}){End}")]
    public static partial Regex MonthAndDay();

    [GeneratedRegex($@"\Gin (?<list>{Month}(?:(?:{Comma}| ?- ?){Month})*){End}")]
    public static partial Regex InMonths();

    [GeneratedRegex($@"\Gbetween (?<from>{Month}) and (?<to>{Month}){End}")]
    public static partial Regex BetweenMonths();

    [GeneratedRegex($@"\Gin year (?<year>[0-9]{{4}}){End}")]
    public static partial Regex Year();
}
