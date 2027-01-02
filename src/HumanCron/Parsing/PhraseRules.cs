using HumanCron.Cron;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Parsing;

/// <summary>
/// Decides what the clauses of a phrase mean together, and refuses clauses that contradict each other
/// </summary>
internal static class PhraseRules
{
    public static ParseResult<ScheduleSpec> Apply(ClausePhrase phrase, TranslationMode mode, SuggestionTarget target)
    {
        if (!phrase.Has(ClauseKind.Interval))
        {
            if (ImpliedUnit(phrase) is not { } unit)
            {
                return Refuse($"\"{phrase.Clauses[0].Text}\" does not say how often to run. Start with \"every\".");
            }

            phrase = phrase with { Spec = phrase.Spec with { Unit = unit } };
        }

        var problem = (mode == TranslationMode.Strict ? FindDateThatNeverOccurs(phrase.Spec) : null) ?? FindContradiction(phrase, target);

        return problem is null
            ? new ParseResult<ScheduleSpec>.Success(ApplyIntervalToRange(phrase))
            : Refuse(problem);
    }

    /// <summary>
    /// "every monday" is weekly. "on 15" and "on last friday" are monthly.
    /// </summary>
    private static IntervalUnit? ImpliedUnit(ClausePhrase phrase)
    {
        if (phrase.Has(ClauseKind.EveryWeekday))
        {
            return IntervalUnit.Weeks;
        }

        return phrase.Find(ScheduleParts.Day) is null ? null : IntervalUnit.Months;
    }

    /// <summary>
    /// The phrase with another interval, when that works on the target: "every day on the 15th at 9am" becomes "every month on the 15th at 9am". All other
    /// words stay, because whoever follows the advice would not notice that one is missing.
    /// </summary>
    private static string ForExample(ClausePhrase phrase, string interval, SuggestionTarget target)
    {
        // "every monday on the 15th" would have to lose one of its days
        if (phrase.Has(ClauseKind.EveryWeekday) || (phrase.Has(ClauseKind.OnWeekday) && phrase.Find(ScheduleParts.Day) is not null))
        {
            return "";
        }

        var others = phrase.Clauses.Where(clause => clause.Kind != ClauseKind.Interval).Select(clause => clause.Text);
        return target.Quote(string.Join(' ', others.Prepend(interval))) is { } working ? $", for example {working}" : "";
    }

    /// <summary>
    /// Clauses that cannot be true together. One of them would have to be dropped, so both modes refuse.
    /// </summary>
    private static string? FindContradiction(ClausePhrase phrase, SuggestionTarget target)
    {
        var spec = phrase.Spec;
        var day = phrase.Find(ScheduleParts.Day);
        var time = phrase.Find(ScheduleParts.Time);
        var hours = phrase.Find(ScheduleParts.Hours);
        var minutes = phrase.Find(ScheduleParts.Minutes);
        var monthly = spec.Unit is IntervalUnit.Months or IntervalUnit.Years;

        if (day is not null && !monthly && !CanRunInside(day, spec))
        {
            return $"Day-of-month (\"{day.Text}\") needs an interval in months or years{ForExample(phrase, "every month", target)}.";
        }

        if (day is not null && RepeatsEachMonth(day) && monthly && spec is not { Unit: IntervalUnit.Months, Interval: 1 })
        {
            return Contradict(PhraseWriter.Interval(spec), day.Text);
        }

        if (time is not null && hours is not null)
        {
            return Contradict(time.Text, hours.Text);
        }

        if (time is not null && minutes is not null && spec.TimeOfDay is { Minute: not 0 })
        {
            return Contradict(time.Text, minutes.Text);
        }

        if (phrase.Find(ClauseKind.MinutesOfEachHour) is { } window && spec.Unit != IntervalUnit.Minutes)
        {
            return $"\"{window.Text}\" needs an interval in minutes{ForExample(phrase, "every 5 minutes", target)}.";
        }

        // "every 5 minutes at minutes 0,30" and "every 90 minutes between 0 and 30 of each hour"
        var sameUnit = spec.Unit switch
        {
            IntervalUnit.Minutes when spec.MinuteList is not null || (spec.MinuteStart is not null && spec.Interval > 59) => minutes,
            IntervalUnit.Hours when spec.HourList is not null || (spec.HourStart is not null && spec.Interval > 23) => hours,
            IntervalUnit.Days when spec.DayStart is not null && spec.Interval > 30 => day,
            _ => null
        };

        return sameUnit is not null && spec.Interval > 1 ? Contradict(PhraseWriter.Interval(spec), sameUnit.Text) : null;
    }

    /// <summary>
    /// "every hour between the 1st and 15th" and "every hour on january 1st" run inside those days
    /// </summary>
    private static bool CanRunInside(Clause day, ScheduleSpec spec) => day.Kind switch
    {
        ClauseKind.DayRange => true,
        ClauseKind.MonthAndDay => spec.Unit is IntervalUnit.Seconds or IntervalUnit.Minutes or IntervalUnit.Hours
                                  || spec is { Unit: IntervalUnit.Days, Interval: 1 },
        _ => false
    };

    private static bool RepeatsEachMonth(Clause day) =>
        day.Text.Contains(" of each month", StringComparison.OrdinalIgnoreCase) ||
        day.Text.Contains(" of every month", StringComparison.OrdinalIgnoreCase);

    private static string Contradict(string first, string second) =>
        $"\"{first}\" and \"{second}\" contradict each other. Use only one of them.";

    private static string? FindDateThatNeverOccurs(ScheduleSpec spec)
    {
        var months = Months(spec.Month);
        if (months.Count == 0 || FindDayAfter(months.Max(LongestLength), spec) is not { } day)
        {
            return null;
        }

        var name = CalendarNames.Months.First(pair => pair.Value == months[0]).Key;
        return spec.LastDayOffset is null
            ? $"There is no day \"{name} {day}\", so it would never run."
            : $"There are never {day} days in {name}, so it would never run.";
    }

    /// <summary>
    /// A day the phrase names that comes after the longest named month ends. Every day of a list must
    /// occur. A range only needs to start inside the month, because "between the 1st and 31st" means all of it.
    /// </summary>
    private static int? FindDayAfter(int length, ScheduleSpec spec)
    {
        IReadOnlyList<int?> days = spec switch
        {
            // "3rd to last day" needs a month of at least 3 days
            { LastDayOffset: { } offset } => [offset + 1],
            { DayList: { Count: > 0 } list } => list.Select(day => (int?)day).ToList(),
            { DayStart: { } start, DayEnd: { } end } => [start <= end ? start : 1],
            _ => [spec.DayOfMonth]
        };

        return days.FirstOrDefault(day => day > length);
    }

    private static IReadOnlyList<int> Months(MonthSpecifier month) => month switch
    {
        MonthSpecifier.Single single => [single.Month],
        MonthSpecifier.Range range => Enumerable.Range(range.Start, range.End - range.Start + 1).ToList(),
        MonthSpecifier.List list => list.Months,
        _ => []
    };

    private static int LongestLength(int month) => DateTime.DaysInMonth(2024, month); // a leap year

    /// <summary>
    /// "every 5 minutes between 0 and 30 of each hour" steps through the range
    /// </summary>
    private static ScheduleSpec ApplyIntervalToRange(ClausePhrase phrase)
    {
        var spec = IntervalUnits.WithInterval(phrase.Spec, phrase.Spec.Interval, phrase.Spec.Unit);
        return phrase.Has(ClauseKind.ClockWindow) ? spec with { EndsOnTheHour = RunsInsideTheHour(spec) } : spec;
    }

    /// <summary>
    /// Whether the schedule can run later than the first moment of an hour
    /// </summary>
    public static bool RunsInsideTheHour(ScheduleSpec spec) => spec switch
    {
        { Unit: IntervalUnit.Seconds } when spec.Interval % 60 != 0 => true,
        { MinuteList: { } minutes } => minutes.Any(minute => minute > 0),
        { MinuteStart: { } start, MinuteEnd: { } end } =>
            RangeValues.Expand(start, end, spec.MinuteStep ?? 1, 60).Any(minute => minute > 0),
        { Unit: IntervalUnit.Seconds } => spec.Interval % 3600 != 0,
        { Unit: IntervalUnit.Minutes } => spec.Interval % 60 != 0,
        _ => false
    };

    private static ParseResult<ScheduleSpec> Refuse(string message) =>
        new ParseResult<ScheduleSpec>.Error(message, ParseErrorReason.NotUnderstood);
}
