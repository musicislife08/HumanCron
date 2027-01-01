using HumanCron.Cron;
using HumanCron.Cron.Days;
using HumanCron.Models.Internal;
using NodaTime;
using Quartz;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HumanCron.Utilities;
using IntervalUnit = HumanCron.Models.Internal.IntervalUnit;

namespace HumanCron.Quartz;

/// <summary>
/// Writes an interval of days, weeks, months or years as a recurrence rule (RFC 5545). Quartz keeps the local time of
/// these when the clocks change.
/// </summary>
internal static class QuartzRecurrenceBuilder
{
    /// <summary>The most positions Quartz reads in a rule</summary>
    private const int MaxPositions = 366;

    /// <summary>
    /// What a rule cannot say, or null when <see cref="Build"/> can write it
    /// </summary>
    public static CompileRefusal? FindProblem(ScheduleSpec spec, QuartzRecurrence recurrence)
    {
        var interval = PhraseWriter.Interval(spec);
        var day = PhraseWriter.Day(spec);
        if (recurrence.Unit == IntervalUnit.Days && (day ?? On(PhraseWriter.Weekdays(spec))) is { } sameChoice)
        {
            return CompileRefusal.WithoutSuggestion(
                $"Quartz cannot combine \"{interval}\" with \"{sameChoice}\", because both say which day to run.");
        }

        return FindUnusableDay(recurrence) is { } reason
            ? IntervalAdvice.RefuseCombination(spec, $"Quartz cannot combine \"{interval}\" with \"{day}\"{reason}.")
            : null;
    }

    /// <summary>
    /// Why a rule has no words for the day, to follow its name, which can be empty. Null when it has.
    /// </summary>
    public static string? FindUnusableDay(QuartzRecurrence recurrence)
    {
        var schedule = recurrence.Fitting;
        var usesPosition = IsFirstWeekday(schedule.Day) || IsLastWeekday(schedule.Day);
        return schedule.Day switch
        {
            NearestWeekday when !usesPosition => "",
            _ when usesPosition && recurrence.Unit == IntervalUnit.Years && schedule.Months.Values(1, 12).Count > 1 => " in more than one month",
            _ when usesPosition && RunsPerDay(schedule) > MaxPositions => $" and more than {MaxPositions} runs on that day",
            _ => null
        };
    }

    public static RecurrenceScheduleBuilder Build(QuartzRecurrence recurrence, DateTimeZone zone) =>
        RecurrenceScheduleBuilder.Create(string.Join(';', Parts(recurrence, zone))).InTimeZone(TimeZoneConverter.ToTimeZoneInfo(zone));

    /// <summary>
    /// A part that is left out comes from the start of the trigger
    /// </summary>
    private static IEnumerable<string> Parts(QuartzRecurrence recurrence, DateTimeZone zone)
    {
        var schedule = recurrence.Fitting;
        yield return recurrence.Unit switch
        {
            IntervalUnit.Days => "FREQ=DAILY",
            IntervalUnit.Weeks => "FREQ=WEEKLY",
            IntervalUnit.Months => "FREQ=MONTHLY",
            IntervalUnit.Years => "FREQ=YEARLY",
            _ => throw new InvalidOperationException($"A recurrence rule does not count {recurrence.Unit}.")
        };
        yield return $"INTERVAL={recurrence.Interval}";

        // Without it, weeks start on Monday
        if (recurrence.WeekStart != DayOfWeek.Monday)
        {
            yield return $"WKST={Name(recurrence.WeekStart)}";
        }

        if (schedule.Year is { } year)
        {
            var end = zone.AtStartOfDay(new LocalDate(year + 1, 1, 1)).ToInstant() - Duration.FromSeconds(1);
            yield return $"UNTIL={end.ToDateTimeUtc().ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture)}";
        }

        if (schedule.Months is not AnyValue)
        {
            yield return $"BYMONTH={List(schedule.Months, 1, 12)}";
        }

        if (recurrence.NamesDay)
        {
            yield return Day(schedule);
        }

        if (recurrence.NamesStart)
        {
            yield return $"BYHOUR={List(schedule.Hours, 0, 23)}";
            yield return $"BYMINUTE={List(schedule.Minutes, 0, 59)}";
            yield return $"BYSECOND={List(schedule.Seconds, 0, 59)}";
        }
    }

    private static string Day(CronSchedule schedule) => schedule.Day switch
    {
        DaysOfMonth days => $"BYMONTHDAY={List(days.Days, 1, 31)}",
        LastDay last => $"BYMONTHDAY=-{last.DaysBefore + 1}",
        DaysAndLastDay days => $"BYMONTHDAY={string.Join(',', days.Days)},-1",
        // A date and a weekday must both match
        WeekdaysOnDates both => $"BYMONTHDAY={List(both.Dates.Days, 1, 31)};BYDAY={Names(both.Weekdays)}",
        WeekdaysInWeeks weeks => $"BYMONTHDAY={string.Join(',', weeks.DaysOfMonth)};BYDAY={Names(weeks.Days)}",
        DaysOfWeek weekdays => $"BYDAY={Names(weekdays.Days)}",
        NthWeekday nth => $"BYDAY={nth.Nth}{Name(nth.Day)}",
        LastDayOfWeek last => $"BYDAY=-1{Name(last.Day)}",
        // A position counts runs, not days, so it covers every run of the first or last weekday
        var day when IsFirstWeekday(day) => $"BYDAY=MO,TU,WE,TH,FR;BYSETPOS={Positions(schedule, 1)}",
        var day when IsLastWeekday(day) => $"BYDAY=MO,TU,WE,TH,FR;BYSETPOS={Positions(schedule, -1)}",
        _ => throw new InvalidOperationException($"Unknown day rule: {schedule.Day.GetType().Name}")
    };

    /// <summary>
    /// The weekday nearest the 1st is never in the month before, so it is the first weekday
    /// </summary>
    private static bool IsFirstWeekday(DayRule day) => day is NearestWeekday { Day: 1 };

    /// <summary>
    /// The weekday nearest the 31st is never in the next month, and Quartz uses the last weekday of shorter months
    /// </summary>
    private static bool IsLastWeekday(DayRule day) => day is LastWeekday or NearestWeekday { Day: 31, MovesMissingDayToLastWeekday: true };

    private static string Positions(CronSchedule schedule, int sign) =>
        string.Join(',', Enumerable.Range(1, RunsPerDay(schedule)).Select(position => sign * position));

    private static int RunsPerDay(CronSchedule schedule) =>
        schedule.Hours.Values(0, 23).Count * schedule.Minutes.Values(0, 59).Count * schedule.Seconds.Values(0, 59).Count;

    private static string List(CronField field, int min, int max) => string.Join(',', field.Values(min, max));

    private static string Names(IEnumerable<DayOfWeek> days) => string.Join(',', days.Select(Name));

    private static string Name(DayOfWeek day) => day.ToString()[..2].ToUpperInvariant();

    private static string? On(string? weekdays) => weekdays is null ? null : $"on {weekdays}";
}
