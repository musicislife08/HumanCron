using HumanCron.Models;
using HumanCron.Models.Internal;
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
        ["tues"] = "tuesday",
        ["weds"] = "wednesday",
        ["thur"] = "thursday",
        ["thurs"] = "thursday",
        ["sept"] = "september"
    };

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

    [GeneratedRegex(@"\b(?:everyday|tues|weds|thurs?|sept)\b")]
    private static partial Regex MisspelledName();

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
