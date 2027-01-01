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

        var problem = (mode == TranslationMode.Strict ? FindInexactMeaning(phrase, target) : null) ?? FindContradiction(phrase, target);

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
    private static string? FindInexactMeaning(ClausePhrase phrase, SuggestionTarget target)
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
                       $"Use only one{ForExample(target, $"{interval} {day.Text}")}.";
            }

            return spec.Unit == IntervalUnit.Months
                ? AskWhichWeekdayOfMonth(spec, phrase.Find(ScheduleParts.Month)?.Text, target)
                : AskWhichWeekdayOfYear(spec, weekday, phrase.Find(ScheduleParts.Month)?.Text, target);
        }

        if (spec.Unit == IntervalUnit.Months && day is null && phrase.Find(ScheduleParts.Month) is { } month)
        {
            return $"\"{DescribeInterval(spec)}\" and \"{month.Text}\" contradict each other." +
                   Try(target, $"every month on the 1st {month.Text}", $"every day {month.Text}");
        }

        return null;
    }

    private static string AskWhichWeekdayOfMonth(ScheduleSpec spec, string? month, SuggestionTarget target)
    {
        var interval = DescribeInterval(spec);
        var date = month is null ? $"{interval} on the 1st" : $"{interval} on the 1st {month}";
        switch (spec.DayPattern)
        {
            case DayPattern.Weekdays:
                return "Which weekday of the month?" + (target.HasSpecialDays
                    ? Try(target, $"{interval} on last weekday", $"{interval} on weekday nearest the 1st")
                    : OfferDate(target, date));
            case DayPattern.Weekends:
                return "Which weekend day of the month?" + (target.HasNthWeekday
                    ? Try(target, $"{interval} on 1st saturday", $"{interval} on last sunday")
                    : OfferDate(target, date));
        }

        var day = FirstWeekday(spec);
        var name = day.ToString().ToLowerInvariant();
        return $"Which {day} of the month?" + (target.HasNthWeekday
            ? Try(target, $"{interval} on 1st {name}", $"{interval} on last {name}")
            : OfferDate(target, date));
    }

    private static string AskWhichWeekdayOfYear(ScheduleSpec spec, Clause weekday, string? month, SuggestionTarget target)
    {
        var interval = DescribeInterval(spec);
        var name = FirstWeekday(spec).ToString().ToLowerInvariant();
        return $"\"{weekday.Text}\" does not say which day of the year." + (target.HasNthWeekday
            ? Try(target, $"{interval} on 1st {name} {month ?? "in january"}", $"{interval} on last {name} {month ?? "in december"}")
            : OfferDate(target, month is null ? $"{interval} on january 1st" : $"{interval} on the 1st {month}"));
    }

    private static string Try(SuggestionTarget target, params IEnumerable<string> phrases) =>
        target.Quote(phrases) is { } working ? $" Try {working}." : "";

    private static string ForExample(SuggestionTarget target, string phrase) =>
        target.Quote(phrase) is { } working ? $", for example {working}" : "";

    /// <summary>
    /// For targets that only know dates and every Monday. A date is not what the user asked for, so it says that.
    /// </summary>
    private static string OfferDate(SuggestionTarget target, string phrase) =>
        $" {target.Name} cannot pick one." +
        (target.Quote(phrase) is { } working ? $" It can run on a date instead, for example {working}." : "");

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
            return $"Day-of-month (\"{day.Text}\") needs an interval in months or years{ForExample(target, $"every month {day.Text}")}.";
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
            return $"\"{window.Text}\" needs an interval in minutes{ForExample(target, $"every 5 minutes {window.Text}")}.";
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
    /// "every 5 minutes between 0 and 30 of each hour" steps through the range
    /// </summary>
    private static ScheduleSpec ApplyIntervalToRange(ClausePhrase phrase)
    {
        var spec = phrase.Spec;
        spec = spec switch
        {
            { Interval: 1 } => spec,
            { Unit: IntervalUnit.Minutes, MinuteStart: not null } => spec with { MinuteStep = spec.Interval },
            { Unit: IntervalUnit.Hours, HourStart: not null } => spec with { HourStep = spec.Interval },
            { Unit: IntervalUnit.Days, DayStart: not null } => spec with { DayStep = spec.Interval },
            _ => spec
        };

        return phrase.Has(ClauseKind.ClockWindow) ? spec with { EndsOnTheHour = RunsInsideTheHour(spec) } : spec;
    }

    /// <summary>
    /// Whether the schedule can run later than the first moment of an hour
    /// </summary>
    private static bool RunsInsideTheHour(ScheduleSpec spec) => spec switch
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
