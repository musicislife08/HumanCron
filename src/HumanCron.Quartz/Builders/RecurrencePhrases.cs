using HumanCron.Cron;
using HumanCron.Cron.Relaxed;
using HumanCron.Formatting;
using HumanCron.Models.Internal;
using System.Collections.Generic;
using System.Linq;
using IntervalUnit = HumanCron.Models.Internal.IntervalUnit;

namespace HumanCron.Quartz;

/// <summary>
/// Says a schedule that counts days, weeks, months or years from a start: "every 2 weeks on friday at 5pm"
/// </summary>
internal static class RecurrencePhrases
{
    /// <summary>
    /// A phrase that Quartz would turn into the same count with the same days and times, or null when there is none
    /// </summary>
    public static string? Find(QuartzRecurrence recurrence) => (
        from count in Counts(recurrence)
        from candidate in PhraseCandidates.Counting(recurrence.Fitting, count.Interval, count.Unit, recurrence.NamesDay, recurrence.NamesStart)
        let phrase = NaturalLanguageFormatter.Format(candidate)
        where Says(phrase, recurrence)
        select phrase).FirstOrDefault();

    /// <summary>
    /// The same in plain words, for messages
    /// </summary>
    public static string Explain(QuartzRecurrence recurrence) => recurrence.NamesStart
        ? ScheduleDescription.DescribeEvery(recurrence.Fitting, recurrence.Interval, recurrence.Unit, recurrence.NamesDay, namesMidnight: true)
        : ScheduleDescription.Every(recurrence.Interval, recurrence.Unit);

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
        if (CronDescriber.Read(phrase) is not { } spec || CompileRules.IsEven(QuartzScheduleBuilder.Simplify(spec)) ||
            CompileRules.FindContradiction(spec, SuggestionTarget.Any) is not null)
        {
            return false;
        }

        var read = QuartzRecurrence.Create(IntervalUnits.InLargestUnit(spec));
        return read.Interval == recurrence.Interval && read.Unit == recurrence.Unit && read.NamesDay == recurrence.NamesDay &&
               read.NamesStart == recurrence.NamesStart && (!read.NamesStart || read.Fitting.HasSameFireTimes(recurrence.Fitting)) &&
               QuartzRecurrenceBuilder.FindProblem(spec, read) is null && CompileRules.FindProblemInResult(spec, read.Fitting, SuggestionTarget.Any) is null;
    }
}
