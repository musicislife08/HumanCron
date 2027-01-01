using HumanCron.Cron.Relaxed;
using HumanCron.Models;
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

        if (CronScheduleCompiler.Compile(spec) is ParseResult<CronSchedule>.Success(var exact) && schedule.HasSameFireTimes(exact))
        {
            return new RelaxedSchedule(schedule, []);
        }

        var runs = ScheduleDescription.Describe(schedule, namesMidnight: spec.TimeOfDay is not null);
        var years = withoutYear.Problems.Count;
        string?[] problems =
        [
            .. draft.Problems.Take(years), ClauseRelaxer.DescribeWeekdayInRange(spec, schedule, dialect), .. draft.Problems.Skip(years), window.Problem, day.Problem
        ];

        return new RelaxedSchedule(schedule, problems.OfType<string>()
            .Select(problem => new ParseWarning(ParseWarningKind.Adjusted, $"{problem} This runs {runs}.")).ToList());
    }
}
