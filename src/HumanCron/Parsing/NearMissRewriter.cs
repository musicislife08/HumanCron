using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace HumanCron.Parsing;

/// <summary>
/// Rewrites common near misses, such as "every monday and thursday", into HumanCron wording. The result
/// is only a guess: the parser suggests it when it parses.
/// </summary>
internal static partial class NearMissRewriter
{
    private const int LongestPhrase = 200;

    /// <summary>"monday and friday", "9am, 12pm, and 5pm"</summary>
    private const string Separator = "(?: ?, ?(?:and )?| and )";

    private const string Time = "(?:noon|midnight|[0-9]{1,2}(?::[0-9]{2})?(?: ?(?:am|pm))?)";

    public static string Rewrite(string phrase)
    {
        var text = phrase.ToLowerInvariant();
        if (text.Length > LongestPhrase)
        {
            return text;
        }

        text = MisspelledName().Replace(text, match => FullNames[match.Value]);
        text = EveryOtherWeekday().Replace(text, "every 2 weeks on $1");
        text = EveryOtherUnit().Replace(text, "every 2 $1s");
        text = OrdinalWord().Replace(text, match => $"{PhraseText.Ordinal(Array.IndexOf(Ordinals, match.Groups["nth"].Value) + 1)} {match.Groups["day"].Value}");
        text = StartsWithDayOfMonth().Replace(text, "every month on $1");
        text = WeekdayRange().Replace(text, "$1-$2");
        text = HoursWithoutName().Replace(text, "$1 between hours $2 and $3");
        text = StartsWithOnWeekday().Replace(text, "every $1");
        text = WeekdayList().Replace(text, match => $"{match.Groups["start"].Value} {WithCommas(match.Groups["list"].Value)}");
        text = MonthList().Replace(text, match => $"in {WithCommas(match.Groups["list"].Value.Replace(" in ", " "))}");
        text = NumberList().Replace(text, match => $"at {match.Groups["unit"].Value}s {WithCommas(match.Groups["list"].Value)}");
        text = DayList().Replace(text, "on the $1");

        // Inside an hour a time is where the interval starts, so two times do not become a list of hours.
        return InsideTheHour().IsMatch(text) ? text : TimeList().Replace(text, JoinTimes);
    }

    private static readonly IReadOnlyDictionary<string, string> FullNames = new Dictionary<string, string>
    {
        ["everyday"] = "every day",
        ["sept"] = "september"
    };

    private static readonly string[] Ordinals = ["first", "second", "third", "fourth", "fifth"];

    private static string WithCommas(string list) =>
        string.Join(',', list.Replace(" and ", ",").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    /// <summary>
    /// "at 9am and 5pm" becomes "at hours 9,17", which needs the same minute in every time
    /// </summary>
    private static string JoinTimes(Match match)
    {
        List<TimeOnly> times = [];
        foreach (Capture capture in match.Groups["time"].Captures)
        {
            var empty = new ScheduleSpec { Interval = 1, Unit = IntervalUnit.Days };
            if (ClauseReader.TimeOfDay(ClausePatterns.TimeOfDay().Match($"at {capture.Value}"), empty)
                is not ParseResult<ScheduleSpec>.Success({ TimeOfDay: { } time }))
            {
                return match.Value;
            }

            times.Add(time);
        }

        var minutes = times.Select(time => time.Minute).Distinct().ToList();
        if (minutes.Count > 1)
        {
            return match.Value;
        }

        var hours = string.Join(',', times.Select(time => time.Hour).Distinct().Order());
        return minutes[0] == 0 ? $"at hours {hours}" : $"at hours {hours} at minutes {minutes[0]}";
    }

    [GeneratedRegex(@"\b(?:everyday|sept)\b")]
    private static partial Regex MisspelledName();

    [GeneratedRegex($@"^every other ({ClausePatterns.Weekday}){ClausePatterns.End}")]
    private static partial Regex EveryOtherWeekday();

    [GeneratedRegex($@"^every other (day|week|month|year|hour|minute|second)s?{ClausePatterns.End}")]
    private static partial Regex EveryOtherUnit();

    // "every second monday" can also mean every other Monday
    [GeneratedRegex($@"(?<!^every )\b(?<nth>second) (?<day>{ClausePatterns.Weekday})\b|\b(?<nth>first|third|fourth|fifth) (?<day>{ClausePatterns.Weekday})\b")]
    private static partial Regex OrdinalWord();

    /// <summary>"1st monday", "every 1st monday", "last friday"</summary>
    [GeneratedRegex($@"^(?:every )?(?:the )?((?:[1-5](?:st|nd|rd|th)|last) {ClausePatterns.Weekday})(?=$|,| )")]
    private static partial Regex StartsWithDayOfMonth();

    [GeneratedRegex($@"\b({ClausePatterns.Weekday}) (?:to|through|until) ({ClausePatterns.Weekday})\b")]
    private static partial Regex WeekdayRange();

    /// <summary>"every day between 9 and 17". With an interval of minutes, these could be minutes too.</summary>
    [GeneratedRegex($@"^(every (?:(?:[0-9]+ )?(?:day|hour)s?|weekday|weekend|{ClausePatterns.Weekday}))\b between ([0-9]+) and ([0-9]+){ClausePatterns.End}(?! of )")]
    private static partial Regex HoursWithoutName();

    [GeneratedRegex($@"^on ({ClausePatterns.Weekday}|weekday|weekend)s?(?=$|,| )(?!.* every )")]
    private static partial Regex StartsWithOnWeekday();

    [GeneratedRegex($@"\b(?<start>every|on) (?<list>{ClausePatterns.Weekday}(?:{Separator}{ClausePatterns.Weekday})+){ClausePatterns.End}")]
    private static partial Regex WeekdayList();

    [GeneratedRegex($@"\bin (?<list>{ClausePatterns.Month}(?:{Separator}(?:in )?{ClausePatterns.Month})+){ClausePatterns.End}")]
    private static partial Regex MonthList();

    [GeneratedRegex($@"\bat (?<unit>hour|minute)s? (?<list>[0-9]+(?:-[0-9]+)?(?:{Separator}[0-9]+(?:-[0-9]+)?)*){ClausePatterns.End}")]
    private static partial Regex NumberList();

    [GeneratedRegex($@"\bon ({ClausePatterns.Day}(?:{Separator}{ClausePatterns.Day})+){ClausePatterns.End}")]
    private static partial Regex DayList();

    [GeneratedRegex(@"\bevery (?:[0-9]+ ?)?(?:second|minute)")]
    private static partial Regex InsideTheHour();

    [GeneratedRegex($@"\bat (?<time>{Time})(?:(?:{Separator}(?:at )?| at )(?<time>{Time}))+{ClausePatterns.End}")]
    private static partial Regex TimeList();
}
