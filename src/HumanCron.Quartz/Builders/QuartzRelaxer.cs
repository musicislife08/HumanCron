using HumanCron.Cron;
using HumanCron.Cron.Days;
using HumanCron.Cron.Relaxed;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Utilities;
using NodaTime;
using System;
using System.Collections.Generic;
using System.Linq;
using CronModelBuilder = HumanCron.Cron.CronScheduleBuilder;
using IntervalUnit = HumanCron.Models.Internal.IntervalUnit;

namespace HumanCron.Quartz;

/// <summary>
/// Finds the closest schedule that Quartz can run, for phrases it cannot run exactly. Quartz counts uneven intervals itself,
/// so those stay as they are wherever a recurrence rule or a calendar interval can have the rest of the phrase.
/// </summary>
internal static class QuartzRelaxer
{
    /// <summary>The longest interval with a second run that Quartz always finds</summary>
    private const int LongestYears = FittingTimes.YearsAhead;

    private const double DaysPerYear = 365.2425;

    private const int DaysPerWeek = 7;

    /// <summary>
    /// Cannot fail for a phrase that the parser accepted. The result has no warnings of its own when it runs exactly when the
    /// phrase says.
    /// </summary>
    public static QuartzRelaxedPlan Relax(ScheduleSpec spec, ZonedDateTime now)
    {
        List<string> problems = [];
        if (QuartzPlanner.FindUnusableYear(spec.Year, now) is { } unusable)
        {
            problems.Add(LeaveOutYear(unusable));
            spec = spec with { Year = null };
        }

        var relaxed = Find(spec, now);
        if (relaxed is null)
        {
            // No schedule can still run in that year
            problems.Add(LeaveOutYear(QuartzPlanner.DescribeRestOfYear(spec.Year!.Value)));
            relaxed = Find(spec with { Year = null }, now)!;
        }

        return relaxed with { Adjustment = relaxed.Adjustment with { Problems = [.. problems, .. relaxed.Adjustment.Problems] } };
    }

    private static string LeaveOutYear(string reason) => $"{reason}, so Quartz leaves out the year.";

    /// <summary>
    /// The closest schedule, or null when no time is left in its year
    /// </summary>
    private static QuartzRelaxedPlan? Find(ScheduleSpec spec, ZonedDateTime now)
    {
        var largest = IntervalUnits.InLargestUnit(spec);
        if (largest is { Unit: IntervalUnit.Weeks, Interval: > 1, DayStart: 1, DayEnd: 31, DayStep: null })
        {
            // That range is every day, so only the weeks say when to run
            return Find(largest with { DayStart = null, DayEnd = null }, now);
        }

        if (largest.Unit < IntervalUnit.Days && !CompileRules.IsEven(QuartzScheduleBuilder.Simplify(spec)) &&
            QuartzCalendarIntervalBuilder.FindProblem(spec with { Year = null }) is null)
        {
            return FindInterval(spec, now);
        }

        if (!TimeZoneConverter.TryToTimeZoneInfo(spec.TimeZone, out _))
        {
            return FindInUtc(spec, now);
        }

        if (CompileRules.IsEven(QuartzScheduleBuilder.Simplify(spec)) || CompileRules.ChoosesMonthsTwice(largest) || largest.Unit < IntervalUnit.Days ||
            (largest.Unit <= IntervalUnit.Weeks && DayRuleReader.OfMonth(largest).Count > 0))
        {
            return FindWithoutCounting(spec, now);
        }

        var draft = new Draft(largest, null, []);
        return largest.Unit == IntervalUnit.Days && DayRuleReader.OfWeek(largest).Count > 0
            ? CountDaysOnWeekdays(draft, spec, now)
            : Count(draft, spec, now);
    }

    /// <summary>
    /// A calendar interval has no end, so it cannot have a year
    /// </summary>
    private static QuartzRelaxedPlan FindInterval(ScheduleSpec spec, ZonedDateTime now)
    {
        List<string> problems = [];
        if (spec.Year is { } year)
        {
            problems.Add($"Quartz cannot run {PhraseWriter.Interval(spec)} only in the year {year:0000}.");
            spec = spec with { Year = null };
        }

        // It counts real time, so the zone only matters for its start
        var zone = TimeZoneConverter.TryToTimeZoneInfo(spec.TimeZone, out _) ? spec.TimeZone : DateTimeZone.Utc;
        var runs = PhraseWriter.Interval(spec) + (spec.TimeOfDay is { } time ? $", counted from {PhraseText.Time(time)}" : "");
        return new QuartzRelaxedPlan(QuartzPlanner.PlanInterval(spec, now, zone), new Adjustment(problems, runs));
    }

    /// <summary>
    /// A schedule that needs no count: cron text, or a rule where a date and a weekday must both match
    /// </summary>
    private static QuartzRelaxedPlan? FindWithoutCounting(ScheduleSpec spec, ZonedDateTime now)
    {
        var relaxed = ScheduleRelaxer.Relax(spec, CronDialect.QuartzWithRules);
        var schedule = relaxed.Schedule.RunBy(CronDialect.Quartz);
        if (FittingTimes.FindNext(schedule, now) is not { } firstRun)
        {
            return null;
        }

        var plan = CronRenderer.UnsupportedDay(schedule.Day, CronDialect.Quartz) is null
            ? QuartzPlanner.PlanCron(schedule, spec.TimeZone)
            : QuartzPlanner.PlanRecurrence(new QuartzRecurrence(1, IntervalUnit.Months, schedule, NamesDay: true, NamesStart: true), firstRun, now, spec.TimeZone);
        return new QuartzRelaxedPlan(plan, new Adjustment(relaxed.Problems, ScheduleDescription.Describe(schedule, relaxed.NamesMidnight)));
    }

    /// <summary>
    /// This computer does not know the user's zone, so Quartz cannot store it. Cron text can be moved to UTC like for a
    /// scheduler that stores no zone. Rules cannot, because days are then counted from another midnight. Only a plain number
    /// of days or weeks is the same everywhere, as long as the clocks never change.
    /// </summary>
    private static QuartzRelaxedPlan? FindInUtc(ScheduleSpec spec, ZonedDateTime now)
    {
        var largest = IntervalUnits.InLargestUnit(spec);
        if (largest is { Unit: IntervalUnit.Days or IntervalUnit.Weeks } && !CompileRules.IsEven(QuartzScheduleBuilder.Simplify(spec)) &&
            QuartzRecurrence.Create(largest) is { NamesStart: false } plain && spec.TimeZone.MinOffset == spec.TimeZone.MaxOffset)
        {
            return new QuartzRelaxedPlan(
                QuartzPlanner.PlanRecurrence(plain, now.LocalDateTime, now, DateTimeZone.Utc), new Adjustment([], Describe(plain, spec)));
        }

        var relaxed = ScheduleRelaxer.Relax(spec, CronDialect.QuartzCronOnly);
        var moved = CronZoneShifter.ShiftToNearest(
            relaxed.Schedule.RunBy(CronDialect.Quartz), spec.TimeZone, DateTimeZone.Utc, now.ToInstant(), CronDialect.QuartzCronOnly);
        if (FittingTimes.FindNext(moved.OnServer, now.WithZone(DateTimeZone.Utc)) is null)
        {
            return null;
        }

        string[] problems = [.. relaxed.Problems, .. moved.Problems.Select(NameUtc)];
        if (problems.Length > 0)
        {
            problems = [$"This computer does not recognize the time zone '{spec.TimeZone.Id}', so Quartz uses cron in UTC.", .. problems];
        }

        var plan = QuartzPlanner.PlanCron(moved.OnServer, DateTimeZone.Utc);
        var clockChange = ClockChangeDetector.Detect(moved.ForUser, spec.TimeZone, DateTimeZone.Utc, now.ToInstant(), moved.Late) is { } change
            ? change with { Message = NameUtc(change.Message) }
            : null;
        return new QuartzRelaxedPlan(
            plan with { Warnings = [.. new[] { SkippedDateDetector.Detect(moved.ForUser, CronDialect.Quartz), clockChange }.OfType<ParseWarning>()] },
            new Adjustment(problems, ScheduleDescription.Describe(moved.ForUser, relaxed.NamesMidnight, moved.Late)));
    }

    /// <summary>
    /// Here UTC is the zone of the trigger, whatever the zone of the server is
    /// </summary>
    private static string NameUtc(string text) => text
        .Replace("on the server (UTC)", "in UTC", StringComparison.Ordinal).Replace("the server (UTC)", "UTC", StringComparison.Ordinal);

    /// <summary>
    /// "every 10 days on monday" is about every 10 days, so every 2 weeks. With several weekdays, the count stays and days that
    /// are none of them are left out, unless that would leave months between two runs.
    /// </summary>
    private static QuartzRelaxedPlan? CountDaysOnWeekdays(Draft draft, ScheduleSpec asked, ZonedDateTime now)
    {
        var spec = draft.Spec;
        var interval = PhraseWriter.Interval(asked);
        var weekdays = PhraseWriter.Weekdays(spec)!;
        if (DayRuleReader.OfWeek(spec)[0].Days.Count > 1 && IntervalRelaxer.DayStep(spec.Interval) is not null)
        {
            return Count(
                draft.Because($"\"{interval}\" and \"on {weekdays}\" both say which day to run, so Quartz uses both."),
                asked, now);
        }

        var weeks = IntervalRelaxer.NearestWhole((double)spec.Interval / DaysPerWeek);
        var weekly = CompileRules.WithoutWeekdays(spec) with { Interval = weeks, Unit = IntervalUnit.Weeks, DayOfWeek = IntervalRelaxer.FirstWeekday(spec) };
        draft = (draft with { Spec = weekly }).Because(
            $"Quartz cannot run {interval} on {PhraseText.Capitalize(weekdays)}, because that is not a whole number of weeks.");

        return weeks > 1
            ? Count(draft, asked, now)
            : FindWithoutCounting(weekly, now) is { } everyWeek
                ? everyWeek with { Adjustment = everyWeek.Adjustment with { Problems = [.. draft.Problems, .. everyWeek.Adjustment.Problems] } }
                : null;
    }

    /// <summary>
    /// A recurrence rule that keeps the interval. Only what such a rule has no words for changes.
    /// </summary>
    /// <param name="draft">The phrase with its interval in the largest unit, which is uneven</param>
    /// <param name="asked">The phrase as it was written, for the messages</param>
    /// <param name="now">The current time in the user's zone</param>
    private static QuartzRelaxedPlan? Count(Draft draft, ScheduleSpec asked, ZonedDateTime now)
    {
        var dialect = CronDialect.QuartzWithRules;
        if (QuartzPlanner.IsTooLong(draft.Spec))
        {
            return CountYears(draft, LongestYears, asked, now);
        }

        var changed = ClauseRelaxer.FillInDecember(ClauseRelaxer.Relax(draft, asked, dialect), asked, dialect);
        var eachPeriod = changed with { Spec = changed.Spec with { Interval = 1 } };
        var readsBoth = changed.Day is null && changed.Spec.DayStart is not null && DayRuleReader.OfWeek(changed.Spec).Count > 0;
        if (readsBoth)
        {
            eachPeriod = eachPeriod with { Day = ChooseInRange(eachPeriod) };
        }

        var window = WindowRelaxer.Relax(eachPeriod, dialect);
        var day = eachPeriod.Day ?? DayRuleReader.OfMonth(changed.Spec).Concat<DayRule>(DayRuleReader.OfWeek(changed.Spec)).FirstOrDefault();
        var recurrence = QuartzRecurrence.Create(changed.Spec, window.Schedule, day);

        string? unusable = null;
        while (QuartzRecurrenceBuilder.FindUnusableDay(recurrence) is { } reason)
        {
            unusable ??= $"Quartz cannot combine \"{PhraseWriter.Interval(asked)}\" with {CronRenderer.UnsupportedDay(recurrence.Fitting.Day, CronDialect.Unix)}{reason}.";
            recurrence = WithDay(recurrence, ReplaceUnusable(recurrence.Fitting.Day));
        }

        var missing = HasEveryDate(recurrence, now) ? null : DayRelaxer.Relax(recurrence.Fitting, dialect);
        if (missing is not null)
        {
            recurrence = WithDay(recurrence, missing.Rule);
        }

        if (recurrence.FindFirstRun(now) is not { } firstRun)
        {
            return recurrence.Fitting.Year is null ? FindWithoutCounting(asked, now) : null;
        }

        if (recurrence.RunsOnce(firstRun.Date))
        {
            // Every 1000 weeks can take longer than Quartz plans ahead to be in January again. The nearest years always are.
            var years = draft.Spec.Unit == IntervalUnit.Years ? 1 : IntervalRelaxer.NearestWhole(IntervalAdvice.Days(draft.Spec) / DaysPerYear);
            return CountYears(draft, years, asked, now);
        }

        string?[] problems =
        [
            .. changed.Problems, readsBoth ? ClauseRelaxer.DescribeWeekdayInRange(asked, recurrence.Fitting, dialect) : null,
            window.Problem, unusable, missing?.Problem
        ];
        return new QuartzRelaxedPlan(
            QuartzPlanner.PlanRecurrence(recurrence, firstRun, now, asked.TimeZone),
            new Adjustment(problems.OfType<string>().ToList(), Describe(recurrence, asked)));
    }

    /// <summary>
    /// The phrase every so many years, because Quartz would never find the second run of its own interval
    /// </summary>
    private static QuartzRelaxedPlan? CountYears(Draft draft, int years, ScheduleSpec asked, ZonedDateTime now)
    {
        var yearly = draft.Spec with { Interval = years, Unit = IntervalUnit.Years };
        draft = (draft with { Spec = yearly }).Because(QuartzPlanner.DescribeSingleRun(asked));
        return years > 1
            ? Count(draft, asked, now)
            : FindWithoutCounting(yearly, now) is { } everyYear
                ? everyYear with { Adjustment = everyYear.Adjustment with { Problems = [.. draft.Problems, .. everyYear.Adjustment.Problems] } }
                : null;
    }

    /// <summary>
    /// The weekdays of a range of days, or its first day when some years have no such weekday
    /// </summary>
    private static DayRule ChooseInRange(Draft draft)
    {
        var range = DayRange.Of(draft.Spec);
        return DayRelaxer.MissesAYear(draft.Build() with { Day = range.Allowed }) ? DayRange.On([range.Dates[0]]) : range.Allowed;
    }

    /// <summary>
    /// The weekday nearest the 15th is the 15th, and the last weekday is the last day. Near the end of a month, the last
    /// weekday is closer and still a weekday.
    /// </summary>
    private static DayRule ReplaceUnusable(DayRule day) => day switch
    {
        NearestWeekday { Day: 29 or 30 } => new LastWeekday(),
        NearestWeekday { Day: < 29 } nearest => new DaysOfMonth(new ValueList([nearest.Day])),
        _ => new LastDay(0)
    };

    /// <summary>
    /// Whether every month in which it runs has all the days, so that nothing is skipped: February 29 every 4 years from a leap
    /// year. A century without a leap year does not count.
    /// </summary>
    private static bool HasEveryDate(QuartzRecurrence recurrence, ZonedDateTime now) =>
        recurrence.Unit >= IntervalUnit.Months && recurrence.FindFirstRun(now) is { } firstRun &&
        recurrence.ReachedMonths(firstRun.Date, now.Date).Where(month => month is not { Month: 2, Year: 2100 }).All(month => recurrence.Fitting.Day switch
        {
            DaysOfMonth { Days: ValueList list, IsWrappedRange: false } => list.Listed.Max() <= DateTime.DaysInMonth(month.Year, month.Month),
            var day => day.DaysIn(month.Year, month.Month).Count > 0
        });

    private static QuartzRecurrence WithDay(QuartzRecurrence recurrence, DayRule day) => recurrence with { Fitting = recurrence.Fitting with { Day = day } };

    private static string Describe(QuartzRecurrence recurrence, ScheduleSpec asked) => recurrence.NamesStart
        ? ScheduleDescription.DescribeEvery(
            recurrence.Fitting, recurrence.Interval, recurrence.Unit, recurrence.NamesDay, namesMidnight: asked.TimeOfDay is not null)
        : ScheduleDescription.Every(recurrence.Interval, recurrence.Unit);
}
