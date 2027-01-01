using HumanCron.Models;
using HumanCron.Models.Internal;
using NodaTime;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Parsing;

/// <summary>
/// Reads a phrase from left to right as a series of clauses. Every word must belong to a clause.
/// </summary>
internal static class PhraseReader
{
    /// <summary>
    /// Most specific first: "on weekday nearest the 15th" before "on weekday", "on 1st monday" before "on 1st",
    /// "between 9am and 5pm of each day" before "between 9am and 5pm"
    /// </summary>
    private static readonly ClauseRule[] Rules =
    [
        new(ClauseKind.Interval, ScheduleParts.Interval, ClausePatterns.Interval(), ClauseReader.Interval),
        new(ClauseKind.EveryWeekday, ScheduleParts.Weekday, ClausePatterns.EveryWeekdayList(), ClauseReader.WeekdayList),
        new(ClauseKind.EveryWeekday, ScheduleParts.Weekday, ClausePatterns.EveryWeekdayRange(), ClauseReader.WeekdayRange),
        new(ClauseKind.EveryWeekday, ScheduleParts.Weekday, ClausePatterns.EveryWeekday(), ClauseReader.Weekday),
        new(ClauseKind.SpecialDay, ScheduleParts.Day, ClausePatterns.LastWeekday(), ClauseReader.LastWeekday),
        new(ClauseKind.SpecialDay, ScheduleParts.Day, ClausePatterns.LastDay(), ClauseReader.LastDay),
        new(ClauseKind.SpecialDay, ScheduleParts.Day, ClausePatterns.DayBeforeLast(), ClauseReader.DayBeforeLast),
        new(ClauseKind.SpecialDay, ScheduleParts.Day, ClausePatterns.NthToLastDay(), ClauseReader.NthToLastDay),
        new(ClauseKind.SpecialDay, ScheduleParts.Day, ClausePatterns.NearestWeekday(), ClauseReader.NearestWeekday),
        new(ClauseKind.SpecialDay, ScheduleParts.Day | ScheduleParts.Weekday, ClausePatterns.LastDayOfWeek(), ClauseReader.LastDayOfWeek),
        new(ClauseKind.SpecialDay, ScheduleParts.Day | ScheduleParts.Weekday, ClausePatterns.NthDayOfWeek(), ClauseReader.NthDayOfWeek),
        new(ClauseKind.OnWeekday, ScheduleParts.Weekday, ClausePatterns.OnWeekdayList(), ClauseReader.WeekdayList),
        new(ClauseKind.OnWeekday, ScheduleParts.Weekday, ClausePatterns.OnWeekdayRange(), ClauseReader.WeekdayRange),
        new(ClauseKind.OnWeekday, ScheduleParts.Weekday, ClausePatterns.OnWeekday(), ClauseReader.Weekday),
        new(ClauseKind.OnWeekday, ScheduleParts.Weekday, ClausePatterns.BetweenWeekdays(), ClauseReader.BetweenWeekdays),
        new(ClauseKind.TimeOfDay, ScheduleParts.Time, ClausePatterns.TimeOfDay(), ClauseReader.TimeOfDay),
        new(ClauseKind.MinuteList, ScheduleParts.Minutes, ClausePatterns.MinuteList(), ClauseReader.MinuteList),
        new(ClauseKind.MinuteRange, ScheduleParts.Minutes, ClausePatterns.MinuteRange(), ClauseReader.MinuteRange),
        new(ClauseKind.MinutesOfEachHour, ScheduleParts.Minutes, ClausePatterns.MinutesOfEachHour(), ClauseReader.MinuteRange),
        new(ClauseKind.HourList, ScheduleParts.Hours, ClausePatterns.HourList(), ClauseReader.HourList),
        new(ClauseKind.HourRange, ScheduleParts.Hours, ClausePatterns.HourRange(), ClauseReader.HourRange),
        new(ClauseKind.ClockWindow, ScheduleParts.Hours, ClausePatterns.ClockWindowOfEachDay(), ClauseReader.HourRange),
        new(ClauseKind.ClockWindow, ScheduleParts.Hours, ClausePatterns.ClockWindow(), ClauseReader.HourRange),
        new(ClauseKind.DayRange, ScheduleParts.Day, ClausePatterns.DayRangeOfMonth(), ClauseReader.DayRange),
        new(ClauseKind.DayRange, ScheduleParts.Day, ClausePatterns.DayRange(), ClauseReader.DayRange),
        new(ClauseKind.MonthAndDay, ScheduleParts.Day | ScheduleParts.Month, ClausePatterns.MonthAndDay(), ClauseReader.MonthAndDay),
        new(ClauseKind.DayOfMonth, ScheduleParts.Day, ClausePatterns.DayOfMonth(), ClauseReader.DayOfMonth),
        new(ClauseKind.DayOfMonth, ScheduleParts.Day, ClausePatterns.DayList(), ClauseReader.DayList),
        new(ClauseKind.Month, ScheduleParts.Month, ClausePatterns.InMonths(), ClauseReader.InMonths),
        new(ClauseKind.Month, ScheduleParts.Month, ClausePatterns.BetweenMonths(), ClauseReader.BetweenMonths),
        new(ClauseKind.Year, ScheduleParts.Year, ClausePatterns.Year(), ClauseReader.Year)
    ];

    /// <param name="phrase">The phrase with single spaces between its words</param>
    /// <param name="timeZone">The time zone of the schedule</param>
    public static ParseResult<ClausePhrase> Read(string phrase, DateTimeZone timeZone)
    {
        // Lowercasing keeps the length, so positions are the same in both texts.
        var text = phrase.ToLowerInvariant();
        var spec = new ScheduleSpec { Interval = 1, Unit = IntervalUnit.Days, TimeZone = timeZone };
        List<Clause> clauses = [];
        var used = ScheduleParts.None;
        var position = 0;

        while (position < text.Length)
        {
            var start = position;
            var found = Rules
                .Select(rule => new { Rule = rule, Match = rule.Pattern.Match(text, start) })
                .FirstOrDefault(candidate => candidate.Match.Success);

            if (found is null)
            {
                return Refuse(start == 0
                    ? $"Could not understand \"{MessageText.Shorten(phrase)}\". " +
                      "Start with how often it runs, like 'every 30 minutes', 'every day' or 'every monday'."
                    : $"Could not understand \"{MessageText.Shorten(phrase[start..])}\".");
            }

            var clause = new Clause(found.Rule.Kind, found.Rule.Parts, phrase.Substring(start, found.Match.Length));
            var repeated = used & clause.Parts;
            if (repeated != ScheduleParts.None)
            {
                return Refuse($"\"{MessageText.Shorten(clause.Text)}\" gives {Describe(repeated)} a second time. A schedule can have only one.");
            }

            var result = found.Rule.Read(found.Match, spec);
            if (result is not ParseResult<ScheduleSpec>.Success(var updated))
            {
                var error = (ParseResult<ScheduleSpec>.Error)result;
                return new ParseResult<ClausePhrase>.Error(error.Message, error.Reason, error.Exception);
            }

            spec = updated;
            used |= clause.Parts;
            clauses.Add(clause);
            position = AfterSeparators(text, start + found.Match.Length);
        }

        return new ParseResult<ClausePhrase>.Success(new ClausePhrase(spec, clauses));
    }

    /// <summary>
    /// Commas and spaces around a clause carry no meaning
    /// </summary>
    private static int AfterSeparators(string text, int position)
    {
        while (position < text.Length && text[position] is ' ' or ',')
        {
            position++;
        }

        return position;
    }

    private static string Describe(ScheduleParts parts) => parts switch
    {
        ScheduleParts.Interval => "the interval",
        ScheduleParts.Weekday => "the day of the week",
        ScheduleParts.Time => "the time",
        ScheduleParts.Minutes => "the minutes",
        ScheduleParts.Hours => "the hours",
        ScheduleParts.Month => "the month",
        ScheduleParts.Year => "the year",
        _ => "the day"
    };

    private static ParseResult<ClausePhrase> Refuse(string message) =>
        new ParseResult<ClausePhrase>.Error(message, ParseErrorReason.NotUnderstood);
}
