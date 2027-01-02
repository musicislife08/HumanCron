using HumanCron.Cron.Days;
using HumanCron.Models.Internal;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron.Relaxed;

/// <summary>
/// Runs something inside a range of days, such as the 1st to the 15th. Measures on real dates how often each candidate
/// runs, and takes the one that is closest to what the phrase asks.
/// </summary>
internal static class DayRangeRelaxer
{
    /// <summary>
    /// Whether the interval is longer than a day and no step through the range says exactly the same. Without a weekday,
    /// "every 3 days between the 1st and 15th" is such a step. One that misses a year, such as every 3 days between the
    /// 31st and 2nd in April, is not.
    /// </summary>
    public static bool ChangesInterval(ScheduleSpec spec) =>
        spec is { DayStart: not null, Unit: <= IntervalUnit.Weeks } && IntervalAdvice.Days(spec) > 1 &&
        (spec.Unit != IntervalUnit.Days || DayRuleReader.OfWeek(spec).Count > 0 || DayRelaxer.MissesAYear(CronScheduleBuilder.Build(spec)));

    /// <summary>
    /// A weekday in a range of days, when the interval needs no change: the days that are both
    /// </summary>
    public static Draft Combine(Draft draft, CronDialect dialect)
    {
        var spec = draft.Spec;
        if (draft.Day is not null || spec.DayStart is null || DayRuleReader.OfWeek(spec).Count == 0)
        {
            return draft;
        }

        // Every 3 months or every year already say which months
        var namesMonths = spec is { Unit: IntervalUnit.Months, Interval: > 1 } or { Unit: IntervalUnit.Years };
        var range = DayRange.Of(spec);
        var measure = new DayRangeMeasure(range, draft.Build());
        return Closest(draft, range, measure, measure.AllowedDays, [], range.Allowed, !namesMonths, dialect);
    }

    /// <summary>
    /// An interval of more than a day. It is relaxed first, and then runs at least once in the range in each of its months.
    /// </summary>
    /// <param name="draft">The phrase with its interval in the largest unit</param>
    /// <param name="dialect">Where it runs</param>
    public static Draft Relax(Draft draft, CronDialect dialect)
    {
        var spec = draft.Spec;
        var days = IntervalAdvice.Days(spec);
        var inWeeks = spec.Unit == IntervalUnit.Weeks;
        var step = inWeeks && spec.Interval > 3 ? null : IntervalRelaxer.DayStep(days);

        // 7 days are a week, which does not step through the dates
        var asDays = inWeeks ? spec with { DayStep = null } : spec;
        var relaxed = draft with { Spec = step is null ? IntervalRelaxer.InMonths(asDays, days) : asDays with { Interval = 1, Unit = IntervalUnit.Days } };

        var range = DayRange.Of(spec);
        var schedule = relaxed.Build();
        var measure = new DayRangeMeasure(range, schedule);
        var everyFew = !inWeeks && step is { } few && few < range.Dates.Count ? DayRangeCandidates.EveryFew(spec, few) : null;
        IReadOnlyList<int> weeks = !inWeeks ? [] : step is not null && spec.Interval > 1 ? [1, 1 + spec.Interval] : [1]; // every 2 weeks are weeks 1 and 3

        // Days count from the start of the range: 3 days from the 1st to the 7th are the 1st, 4th and 7th
        if (everyFew is not null)
        {
            return Closest(relaxed, range, measure, measure.Count(everyFew), weeks, everyFew, range.Weekdays.Count > 0, dialect);
        }

        if (range.Weekdays.Count == 0)
        {
            return Closest(relaxed, range, measure, Math.Max(measure.MonthsWithDay, measure.AllowedDays / days), weeks, null, false, dialect);
        }

        // Weeks run on all of their weekdays, days on one
        var candidates = new DayRangeCandidates(range, schedule);
        var kept = spec is { Unit: IntervalUnit.Weeks, Interval: 1 } ? range.Allowed
            : candidates.InWeeks(inWeeks ? weeks : [1], inWeeks ? range.Weekdays.Count : 1);
        if (dialect.BothDayFieldsMatch && measure.Run(kept, schedule.Months) is { Count: var runs })
        {
            return Closest(relaxed, range, measure, runs, weeks, kept, true, dialect);
        }

        // Where the one weekday is lost anyway, any of them counts. 1000 hours are longer than the month they become.
        var share = step is null ? Math.Min(1, IntervalAdvice.Days(relaxed.Spec) / days) : 1;
        return Closest(relaxed, range, measure, share * (inWeeks ? measure.Count(kept) : measure.MonthsWithDay), weeks, kept, true, dialect);
    }

    /// <summary>
    /// Whether the range has one of the weekdays in every year, in the months of a schedule
    /// </summary>
    public static bool HasWeekdayEveryYear(ScheduleSpec spec, CronSchedule schedule) =>
        !DayRelaxer.MissesAYear(schedule with { Day = DayRange.Of(spec).Allowed });

    /// <summary>
    /// The candidate that is closest in how often it runs, then in its weekdays. On a tie, the one that runs less often.
    /// </summary>
    /// <param name="draft">The phrase with its relaxed interval</param>
    /// <param name="range">Where it may run</param>
    /// <param name="measure">Counts real dates in the months of the draft</param>
    /// <param name="asked">How many runs the phrase asks for in all sampled years</param>
    /// <param name="weeks">The weeks of the range that an interval of weeks runs in, otherwise none</param>
    /// <param name="exact">The days that the relaxed interval means, or null when no days do</param>
    /// <param name="canSkipMonths">Whether the phrase leaves the months open, unless it names them</param>
    /// <param name="dialect">Where it runs</param>
    private static Draft Closest(
        Draft draft, DayRange range, DayRangeMeasure measure, double asked, IReadOnlyList<int> weeks, DayRule? exact,
        bool canSkipMonths, CronDialect dialect)
    {
        asked = Math.Max(1, asked); // a single year can have no such day at all
        var candidates = new DayRangeCandidates(range, draft.Build());
        List<DayCandidate> all = [];
        if (exact is DaysOfMonth || (exact is not null && dialect.BothDayFieldsMatch))
        {
            // The whole month reads better as every 3 days, like the interval without a range
            all.Add(new DayCandidate(exact is DaysOfMonth { Days: Step { Start: 1, End: 31 } whole } ? new DaysOfMonth(whole with { End = null }) : exact));
        }

        if (dialect.BothDayFieldsMatch)
        {
            all.AddRange(candidates.OnWeekdays());
        }

        all.AddRange(candidates.OnDates(weeks, asked / measure.Months));
        if (canSkipMonths && draft.Spec.Month is MonthSpecifier.None && asked < measure.Months)
        {
            all.AddRange(candidates.InFewerMonths());
        }

        var closest = (
            from candidate in all.Select(any => any with { Day = WithoutMissingDates(any.Day, candidates.LongestMonth) }).Distinct()
            let changed = With(draft, candidate)
            let runs = measure.Run(candidate.Day, changed.Build().Months)
            where runs is not null
            orderby IntervalAdvice.Ratio(runs.Count, asked), measure.ShareOnWeekdays(runs) descending, runs.Count
            select changed).FirstOrDefault();

        // February never has a 30th. Then the first date of the range becomes the last day of the month.
        return closest ?? draft with { Day = DayRange.On([range.Dates[0]]) };
    }

    /// <summary>
    /// Nobody should read that something runs on the 31st of February. A range from the 1st to the 31st keeps its own words.
    /// </summary>
    private static DayRule WithoutMissingDates(DayRule day, int longestMonth) => day switch
    {
        DaysOfMonth { Days: ValueList listed } => DayRange.On(listed.Listed.Where(date => date <= longestMonth)),
        WeekdaysOnDates { Dates.Days: ValueList listed } both => both with { Dates = DayRange.On(listed.Listed.Where(date => date <= longestMonth)) },
        _ => day
    };

    private static Draft With(Draft draft, DayCandidate candidate) =>
        draft with { Day = candidate.Day, Spec = candidate.Month is { } months ? draft.Spec with { Month = months } : draft.Spec };
}
