using HumanCron.Cron;
using HumanCron.Cron.Days;
using HumanCron.Cron.Relaxed;
using HumanCron.Formatting;
using HumanCron.Models.Internal;
using NodaTime;
using System;
using System.Collections.Generic;
using System.Linq;
using IntervalUnit = HumanCron.Models.Internal.IntervalUnit;

namespace HumanCron.Quartz;

/// <summary>
/// Says a schedule that counts days, weeks, months or years from a start: "every 2 weeks on friday at 5pm"
/// </summary>
internal static class RecurrencePhrases
{
    private const int ShortestMonth = 28;

    /// <summary>
    /// A phrase that Quartz would turn into the same count with the same days and times, or null when there is none
    /// </summary>
    public static string? Find(QuartzRecurrence recurrence) => (
        from count in Counts(recurrence)
        from candidate in PhraseCandidates.Counting(recurrence.Fitting, count.Interval, count.Unit, recurrence.NamesDay, recurrence.NamesStart)
        let phrase = NaturalLanguageFormatter.Format(InOrder(candidate, recurrence))
        where Says(phrase, recurrence)
        select phrase).FirstOrDefault();

    /// <summary>
    /// The same in plain words, for messages
    /// </summary>
    /// <param name="recurrence">The schedule</param>
    /// <param name="firstRun">Its first run, which has the day and the time that the schedule leaves open. Null when that is not known.</param>
    public static string Explain(QuartzRecurrence recurrence, LocalDateTime? firstRun)
    {
        if (firstRun is not { } first)
        {
            return recurrence.NamesStart ? Describe(recurrence, recurrence.Fitting, recurrence.NamesDay) : ScheduleDescription.Every(recurrence.Interval, recurrence.Unit);
        }

        var fitting = recurrence.NamesStart ? recurrence.Fitting : recurrence.Fitting with
        {
            Hours = new ValueList([first.Hour]), Minutes = new ValueList([first.Minute]), Seconds = new ValueList([first.Second])
        };
        if (recurrence.NamesDay || recurrence.Unit == IntervalUnit.Days)
        {
            return Describe(recurrence, fitting, recurrence.NamesDay);
        }

        return recurrence.Unit switch
        {
            IntervalUnit.Weeks => Describe(recurrence, fitting with { Day = new DaysOfWeek([(DayOfWeek)((int)first.DayOfWeek % 7)]) }, namesDay: true),
            // Shorter months use their last day instead, so the 31st would not be true
            _ when first.Day > ShortestMonth => Describe(recurrence, fitting, namesDay: false),
            IntervalUnit.Years => Describe(recurrence, fitting with { Day = On(first.Day), Months = new ValueList([first.Month]) }, namesDay: true),
            _ => Describe(recurrence, fitting with { Day = On(first.Day) }, namesDay: true)
        };
    }

    private static string Describe(QuartzRecurrence recurrence, CronSchedule fitting, bool namesDay) =>
        ScheduleDescription.DescribeEvery(InOrder(fitting, recurrence), recurrence.Interval, recurrence.Unit, namesDay, namesMidnight: true);

    /// <summary>
    /// "Saturday and Sunday" when a counted week starts on Monday
    /// </summary>
    public static CronSchedule InOrder(CronSchedule fitting, QuartzRecurrence recurrence) => recurrence.Unit == IntervalUnit.Weeks && fitting.Day is DaysOfWeek weekdays
        ? fitting with { Day = weekdays.InOrderFrom(recurrence.WeekStart) }
        : fitting;

    /// <summary>
    /// "friday,sunday", because the Sunday comes after the Friday
    /// </summary>
    private static ScheduleSpec InOrder(ScheduleSpec candidate, QuartzRecurrence recurrence) => candidate.DayOfWeekList is { } days
        ? candidate with { DayOfWeekList = new DaysOfWeek(days).InOrderFrom(recurrence.WeekStart).Days }
        : candidate;

    private static DaysOfMonth On(int day) => new(new ValueList([day]));

    /// <summary>
    /// "every 7 days" counts from its start, but "every week" is every Sunday. Cron also has the first of every year, but not "every 12 months" from a start.
    /// </summary>
    private static IEnumerable<ScheduleSpec> Counts(QuartzRecurrence recurrence)
    {
        var count = new ScheduleSpec { Interval = recurrence.Interval, Unit = recurrence.Unit };
        return recurrence.Unit == IntervalUnit.Weeks ? [count, count with { Interval = recurrence.Interval * 7, Unit = IntervalUnit.Days }] : [count];
    }

    private static bool Says(string phrase, QuartzRecurrence recurrence)
    {
        if (CronDescriber.Read(phrase) is not { } spec || CompileRules.IsEven(IntervalUnits.Simplify(spec)) ||
            CompileRules.FindContradiction(spec, SuggestionTarget.Any) is not null)
        {
            return false;
        }

        var largest = IntervalUnits.InLargestUnit(spec);
        if (QuartzPlanner.IsTooLong(largest))
        {
            return false;
        }

        var read = QuartzRecurrence.Create(largest);
        return read.Interval == recurrence.Interval && read.Unit == recurrence.Unit && read.NamesDay == recurrence.NamesDay &&
               read.NamesStart == recurrence.NamesStart && (!read.NamesStart || read.Fitting.HasSameFireTimes(recurrence.Fitting)) &&
               QuartzRecurrenceBuilder.FindProblem(spec, read) is null && CompileRules.FindProblemInResult(spec, read.Fitting, SuggestionTarget.Any) is null;
    }
}
