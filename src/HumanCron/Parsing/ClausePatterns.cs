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
        "(?:monday|tuesday|wednesday|thursday|friday|saturday|sunday|mon|tue|wed|thu|fri|sat|sun)";

    /// <summary>"15", "15th"</summary>
    internal const string Day = "[0-9]+(?:st|nd|rd|th)?";

    /// <summary>"0,15,30", "9-12,14"</summary>
    internal const string NumberList = "[0-9]+(?:-[0-9]+)?(?: ?, ?[0-9]+(?:-[0-9]+)?)*";

    /// <summary>The end of the phrase, or a space with an optional comma in front of it</summary>
    internal const string End = "(?=$|,? )";

    private const string OfMonth = " of (?:each |every |the )?month";

    [GeneratedRegex($@"\Gevery (?:(?<count>[0-9]+) ?)?(?<unit>second|minute|hour|day|week|month|year)s?{End}")]
    public static partial Regex Interval();

    [GeneratedRegex($@"\Gevery (?<days>{Weekday}(?: ?, ?{Weekday})+){End}")]
    public static partial Regex EveryWeekdayList();

    [GeneratedRegex($@"\Gevery (?<from>{Weekday}) ?- ?(?<to>{Weekday}){End}")]
    public static partial Regex EveryWeekdayRange();

    [GeneratedRegex($@"\Gevery (?<day>{Weekday}|weekdays?|weekends?){End}")]
    public static partial Regex EveryWeekday();

    [GeneratedRegex($@"\Gon (?<days>{Weekday}(?: ?, ?{Weekday})+){End}")]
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

    [GeneratedRegex($@"\Gbetween (?<from>[0-9]+) and (?<to>[0-9]+) of each hour{End}")]
    public static partial Regex MinutesOfEachHour();

    [GeneratedRegex($@"\Gat hours (?<list>{NumberList}){End}")]
    public static partial Regex HourList();

    [GeneratedRegex($@"\Gbetween hours (?<from>[0-9]+)(?: ?(?<fromHalf>am|pm))? and (?<to>[0-9]+)(?: ?(?<toHalf>am|pm))?{End}")]
    public static partial Regex HourRange();

    [GeneratedRegex($@"\Gbetween (?<from>[0-9]+) ?(?<fromHalf>am|pm) and (?<to>[0-9]+) ?(?<toHalf>am|pm){End}")]
    public static partial Regex ClockWindow();

    [GeneratedRegex($@"\Gbetween (?<from>[0-9]+)(?: ?(?<fromHalf>am|pm))? and (?<to>[0-9]+)(?: ?(?<toHalf>am|pm))? of each day{End}")]
    public static partial Regex ClockWindowOfEachDay();

    [GeneratedRegex($@"\Gbetween (?:the )?(?<from>[0-9]+)(?:st|nd|rd|th) and (?:the )?(?<to>[0-9]+)(?:st|nd|rd|th){End}")]
    public static partial Regex DayRange();

    [GeneratedRegex($@"\Gbetween (?:the )?(?<from>[0-9]+)(?:st|nd|rd|th)? and (?:the )?(?<to>[0-9]+)(?:st|nd|rd|th)?{OfMonth}{End}")]
    public static partial Regex DayRangeOfMonth();

    [GeneratedRegex($@"\Gon (?<day>{Day})(?:{OfMonth})?{End}")]
    public static partial Regex DayOfMonth();

    [GeneratedRegex($@"\Gon the (?<list>{Day}(?:-{Day})?(?:(?: ?, ?(?:and )?| and ){Day}(?:-{Day})?)*)(?:{OfMonth})?{End}")]
    public static partial Regex DayList();

    [GeneratedRegex($@"\G(?:on )?(?:the )?last weekday(?:{OfMonth})?{End}")]
    public static partial Regex LastWeekday();

    [GeneratedRegex($@"\G(?:on )?(?:the )?last day(?:{OfMonth})?{End}")]
    public static partial Regex LastDay();

    [GeneratedRegex($@"\G(?:on )?(?:the )?day before (?:the )?last(?: day)?(?:{OfMonth})?{End}")]
    public static partial Regex DayBeforeLast();

    [GeneratedRegex($@"\G(?:on )?(?:the )?(?<nth>[0-9]+)(?:st|nd|rd|th) to last day(?:{OfMonth})?{End}")]
    public static partial Regex NthToLastDay();

    [GeneratedRegex($@"\G(?:on )?(?:the )?last (?<day>{Weekday})(?:{OfMonth})?{End}")]
    public static partial Regex LastDayOfWeek();

    [GeneratedRegex($@"\G(?:on )?(?:the )?(?<nth>[0-9]+)(?:st|nd|rd|th) (?<day>{Weekday})(?:{OfMonth})?{End}")]
    public static partial Regex NthDayOfWeek();

    [GeneratedRegex($@"\G(?:on )?(?:the )?weekday nearest (?:the )?(?<day>{Day})(?:{OfMonth})?{End}")]
    public static partial Regex NearestWeekday();

    [GeneratedRegex($@"\Gon (?<month>{Month}) (?<day>{Day}){End}")]
    public static partial Regex MonthAndDay();

    [GeneratedRegex($@"\Gin (?<list>{Month}(?: ?[,-] ?{Month})*){End}")]
    public static partial Regex InMonths();

    [GeneratedRegex($@"\Gbetween (?<from>{Month}) and (?<to>{Month}){End}")]
    public static partial Regex BetweenMonths();

    [GeneratedRegex($@"\Gin year (?<year>[0-9]{{4}}){End}")]
    public static partial Regex Year();
}
