using HumanCron.Models;
using HumanCron.Models.Internal;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Parsing;

/// <summary>
/// Decides what the clauses of a phrase mean together, and refuses clauses that contradict each other
/// </summary>
internal static class PhraseRules
{
    public static ParseResult<ScheduleSpec> Apply(ClausePhrase phrase, TranslationMode mode)
    {
        if (!phrase.Has(ClauseKind.Interval))
        {
            if (ImpliedUnit(phrase) is not { } unit)
            {
                return Refuse($"\"{phrase.Clauses[0].Text}\" does not say how often to run. Start with \"every\".");
            }

            phrase = phrase with { Spec = phrase.Spec with { Unit = unit } };
        }

        var problem = (mode == TranslationMode.Strict ? FindInexactMeaning(phrase) : null) ?? FindContradiction(phrase);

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
    /// Phrases that do not say exactly when to run. Relaxed mode accepts them, and the converter picks the
    /// closest schedule.
    /// </summary>
    private static string? FindInexactMeaning(ClausePhrase phrase)
    {
        var spec = phrase.Spec;
        if (FindDateThatNeverOccurs(spec) is { } neverOccurs)
        {
            return neverOccurs;
        }

        if (spec.Unit is not (IntervalUnit.Months or IntervalUnit.Years))
        {
            return null;
        }

        var day = phrase.Find(ScheduleParts.Day);
        if (FindPlainWeekday(phrase) is { } weekday)
        {
            if (day is not null)
            {
                var interval = RepeatsEachMonth(day) ? "every month" : DescribeInterval(spec);
                return $"\"{weekday.Text}\" and \"{day.Text}\" both say which day to run. " +
                       $"Use only one, for example \"{interval} {day.Text}\".";
            }

            return spec.Unit == IntervalUnit.Months ? AskWhichWeekdayOfMonth(spec) : null;
        }

        if (spec.Unit == IntervalUnit.Months && day is null && phrase.Find(ScheduleParts.Month) is { } month)
        {
            return $"\"{DescribeInterval(spec)}\" and \"{month.Text}\" contradict each other. " +
                   $"Try \"every month on the 1st {month.Text}\" or \"every day {month.Text}\".";
        }

        return null;
    }

    private static string AskWhichWeekdayOfMonth(ScheduleSpec spec)
    {
        var interval = DescribeInterval(spec);
        switch (spec.DayPattern)
        {
            case DayPattern.Weekdays:
                return $"Which weekday of the month? Try \"{interval} on last weekday\" or \"{interval} on weekday nearest the 1st\".";
            case DayPattern.Weekends:
                return $"Which weekend day of the month? Try \"{interval} on 1st saturday\" or \"{interval} on last sunday\".";
        }

        var day = FirstWeekday(spec);
        var name = day.ToString().ToLowerInvariant();
        return $"Which {day} of the month? Try \"{interval} on 1st {name}\" or \"{interval} on last {name}\".";
    }

    /// <summary>
    /// Clauses that cannot be true together. One of them would have to be dropped, so both modes refuse.
    /// </summary>
    private static string? FindContradiction(ClausePhrase phrase)
    {
        var spec = phrase.Spec;
        var day = phrase.Find(ScheduleParts.Day);
        var time = phrase.Find(ScheduleParts.Time);
        var hours = phrase.Find(ScheduleParts.Hours);
        var minutes = phrase.Find(ScheduleParts.Minutes);
        var monthly = spec.Unit is IntervalUnit.Months or IntervalUnit.Years;

        if (day is not null && !monthly && !CanRunInside(day, spec))
        {
            return $"Day-of-month (\"{day.Text}\") needs an interval in months or years, for example \"every month {day.Text}\".";
        }

        if (spec.Unit == IntervalUnit.Years && day is null && FindPlainWeekday(phrase) is { } weekday)
        {
            var name = (spec.DayPattern is null ? FirstWeekday(spec) : DayOfWeek.Monday).ToString().ToLowerInvariant();
            var month = phrase.Find(ScheduleParts.Month)?.Text;
            return $"\"{weekday.Text}\" does not say which day of the year. " +
                   $"Try \"{DescribeInterval(spec)} on 1st {name} {month ?? "in january"}\" " +
                   $"or \"{DescribeInterval(spec)} on last {name} {month ?? "in december"}\".";
        }

        if (day is not null && RepeatsEachMonth(day) && monthly && spec is not { Unit: IntervalUnit.Months, Interval: 1 })
        {
            return Contradict(DescribeInterval(spec), day.Text);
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
            return $"\"{window.Text}\" needs an interval in minutes, for example \"every 5 minutes {window.Text}\".";
        }

        // "every 5 minutes at minutes 0,30" and "every 90 minutes between 0 and 30 of each hour"
        var sameUnit = spec.Unit switch
        {
            IntervalUnit.Minutes when spec.MinuteList is not null || (spec.MinuteStart is not null && spec.Interval > 59) => minutes,
            IntervalUnit.Hours when spec.HourList is not null || (spec.HourStart is not null && spec.Interval > 23) => hours,
            IntervalUnit.Days when spec.DayStart is not null && spec.Interval > 30 => day,
            _ => null
        };

        return sameUnit is not null && spec.Interval > 1 ? Contradict(DescribeInterval(spec), sameUnit.Text) : null;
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
        day.Text.EndsWith("of each month", StringComparison.OrdinalIgnoreCase) ||
        day.Text.EndsWith("of every month", StringComparison.OrdinalIgnoreCase);

    private static string Contradict(string first, string second) =>
        $"\"{first}\" and \"{second}\" contradict each other. Use only one of them.";

    private static string? FindDateThatNeverOccurs(ScheduleSpec spec)
    {
        var months = Months(spec.Month);
        if (months.Count == 0 || EarliestDay(spec) is not { } day || months.Any(month => day <= LongestLength(month)))
        {
            return null;
        }

        var name = CalendarNames.Months.First(pair => pair.Value == months[0]).Key;
        return spec.LastDayOffset is null
            ? $"There is no day \"{name} {day}\", so this would never run."
            : $"There are never {day} days in {name}, so this would never run.";
    }

    /// <summary>
    /// The smallest day of the month the phrase names. "3rd to last day" needs a month of at least 3 days.
    /// </summary>
    private static int? EarliestDay(ScheduleSpec spec) => spec switch
    {
        { LastDayOffset: { } offset } => offset + 1,
        { DayList: { Count: > 0 } days } => days.Min(),
        { DayStart: { } start, DayEnd: { } end } => start <= end ? start : 1,
        _ => spec.DayOfMonth
    };

    private static IReadOnlyList<int> Months(MonthSpecifier month) => month switch
    {
        MonthSpecifier.Single single => [single.Month],
        MonthSpecifier.Range range => Enumerable.Range(range.Start, range.End - range.Start + 1).ToList(),
        MonthSpecifier.List list => list.Months,
        _ => []
    };

    private static int LongestLength(int month) => DateTime.DaysInMonth(2024, month); // a leap year

    private static Clause? FindPlainWeekday(ClausePhrase phrase) =>
        phrase.Find(ClauseKind.EveryWeekday) ?? phrase.Find(ClauseKind.OnWeekday);

    private static DayOfWeek FirstWeekday(ScheduleSpec spec) =>
        spec.DayOfWeek ?? spec.DayOfWeekStart ?? spec.DayOfWeekList?[0] ?? DayOfWeek.Monday;

    private static string DescribeInterval(ScheduleSpec spec)
    {
        var unit = spec.Unit.ToString().ToLowerInvariant();
        return spec.Interval == 1 ? $"every {unit[..^1]}" : $"every {spec.Interval} {unit}";
    }

    /// <summary>
    /// "every 5 minutes between 0 and 30 of each hour" steps through the range. A window of clock times
    /// ends on the hour, which matters when the schedule runs inside the hour.
    /// </summary>
    private static ScheduleSpec ApplyIntervalToRange(ClausePhrase phrase)
    {
        var spec = phrase.Spec;
        if (phrase.Has(ClauseKind.ClockWindow))
        {
            spec = spec with
            {
                EndsOnTheHour = spec.Unit is IntervalUnit.Seconds or IntervalUnit.Minutes
                                || phrase.Find(ScheduleParts.Minutes) is not null
            };
        }

        return spec switch
        {
            { Interval: 1 } => spec,
            { Unit: IntervalUnit.Minutes, MinuteStart: not null } => spec with { MinuteStep = spec.Interval },
            { Unit: IntervalUnit.Hours, HourStart: not null } => spec with { HourStep = spec.Interval },
            { Unit: IntervalUnit.Days, DayStart: not null } => spec with { DayStep = spec.Interval },
            _ => spec
        };
    }

    private static ParseResult<ScheduleSpec> Refuse(string message) =>
        new ParseResult<ScheduleSpec>.Error(message, ParseErrorReason.NotUnderstood);
}
