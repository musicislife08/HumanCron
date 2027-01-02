using HumanCron.Cron.Days;
using HumanCron.Cron.Relaxed;
using HumanCron.Models.Internal;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Finds the closest schedule a scheduler can run, for phrases it cannot run exactly. How often it runs matters most,
/// then the day, then the time. On a tie, the schedule that runs less often wins.
/// Strict mode never comes here.
/// </summary>
internal static class ScheduleRelaxer
{
    /// <summary>
    /// Cannot fail for a phrase that the parser accepted, because the parser refuses contradictions in both modes.
    /// The result runs at least once a year, unless it is limited to one year.
    /// </summary>
    public static RelaxedSchedule Relax(ScheduleSpec spec, CronDialect dialect)
    {
        var withoutYear = YearRelaxer.Relax(new Draft(spec, null, []), dialect);
        var draft = ClauseRelaxer.Relax(withoutYear, spec, dialect);
        draft = IntervalRelaxer.Relax(draft, spec, dialect);
        draft = DayRangeRelaxer.Combine(draft, dialect);
        draft = ClauseRelaxer.FillInDecember(draft, spec, dialect);

        var window = WindowRelaxer.Relax(draft, dialect);
        var day = DayRelaxer.Relax(window.Schedule, dialect);
        var schedule = window.Schedule with { Day = day.Rule };
        var namesMidnight = spec.TimeOfDay is not null;

        var wrapped = WrappedWindow.DescribeProblem(draft.Spec, schedule, dialect.Name, PhraseWriter.Interval(spec));

        // A time that says nothing is dropped, which does not change when it runs
        var simplified = IntervalUnits.Simplify(spec);
        var dropsTime = CompileRules.HasTimeWithoutEffect(simplified);
        var written = dropsTime ? simplified with { TimeOfDay = null } : simplified;
        var runsAsWritten = CompileRules.RunsByDate(written) && schedule.HasSameFireTimes(CronScheduleBuilder.Build(written));
        schedule = runsAsWritten && wrapped is not null ? WithoutMissingDates(schedule) : schedule;
        if (runsAsWritten && !dropsTime)
        {
            return new RelaxedSchedule(schedule, wrapped is null ? [] : [wrapped], namesMidnight);
        }

        var years = withoutYear.Problems.Count;
        string?[] problems =
        [
            .. draft.Problems.Take(years), ClauseRelaxer.DescribeWeekdayInRange(spec, schedule, dialect), .. draft.Problems.Skip(years), window.Problem, wrapped, day.Problem
        ];

        return new RelaxedSchedule(schedule, problems.OfType<string>().ToList(), namesMidnight);
    }

    /// <summary>
    /// Between the 25th and 5th in February has no 30th and 31st
    /// </summary>
    private static CronSchedule WithoutMissingDates(CronSchedule schedule) => schedule.Day is DaysOfMonth { IsWrappedRange: true } range
        ? schedule with { Day = range with { Days = new ValueList(schedule.SampleDates().Select(date => date.Day).Distinct().Order().ToList()) } }
        : schedule;
}
