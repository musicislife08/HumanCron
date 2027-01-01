using HumanCron.Cron.Days;
using HumanCron.Models.Internal;
using System;

namespace HumanCron.Cron.Relaxed;

/// <summary>
/// Settles what a phrase says twice or leaves open: a date and a weekday, or a month without a day
/// </summary>
internal static class ClauseRelaxer
{
    public static Draft Relax(Draft draft, CronDialect dialect)
    {
        draft = DropWeekday(draft, dialect);
        draft = DropUnusedTime(draft, dialect);
        draft = DropMonthInterval(draft, dialect);
        return PickDay(draft, dialect);
    }

    /// <summary>
    /// The last day of a year is in December, while cron fills in January
    /// </summary>
    public static Draft FillInDecember(Draft draft, ScheduleSpec asked, CronDialect dialect) =>
        draft is { Day: null, Spec: { Month: MonthSpecifier.None } spec } &&
        spec is { Unit: IntervalUnit.Years } or { Unit: IntervalUnit.Months, Interval: 12 } &&
        DayRuleReader.OfMonth(spec) is [LastDay or LastWeekday or LastDayOfWeek]
            ? (draft with { Spec = spec with { Month = new MonthSpecifier.Single(12) } })
            .Because($"\"{PhraseWriter.Interval(asked)} {PhraseWriter.Day(asked)}\" does not say which month, so December is used for {dialect.Name}.")
            : draft;

    /// <summary>
    /// The day of the month stays. Inside a range of days, the schedule still runs about as often as the weekday occurs
    /// there: every Monday between the 1st and 7th is once in those days.
    /// </summary>
    private static Draft DropWeekday(Draft draft, CronDialect dialect)
    {
        if (PhraseWriter.Day(draft.Spec) is not { } day || PhraseWriter.Weekdays(draft.Spec) is not { } weekdays)
        {
            return draft;
        }

        var spec = draft.Spec.DayStart is null ? draft.Spec : DayRangeRelaxer.Spread(draft.Spec);
        return (draft with { Spec = CompileRules.WithoutWeekdays(spec) })
            .Because($"\"{day}\" and \"on {weekdays}\" both say which day to run, so only \"{day}\" is used for {dialect.Name}.");
    }

    /// <summary>
    /// "every hour at minutes 0,30 at 9am": the interval says how often, so the hour goes
    /// </summary>
    private static Draft DropUnusedTime(Draft draft, CronDialect dialect)
    {
        var spec = draft.Spec;
        var choosesMinutes = spec.MinuteList is { Count: > 0 } || spec.MinuteStart.HasValue;
        var runsEveryHour = spec is { Unit: IntervalUnit.Seconds or IntervalUnit.Minutes } or { Unit: IntervalUnit.Hours, Interval: 1 };

        return choosesMinutes && runsEveryHour && PhraseWriter.Time(spec) is { } time
            ? (draft with { Spec = spec with { TimeOfDay = null } })
            .Because($"\"{PhraseWriter.Interval(spec)}\" and \"{time}\" do not say whether to run only in that hour, so \"{time}\" is not used for {dialect.Name}.")
            : draft;
    }

    /// <summary>
    /// "every 3 months on april 10" is every April 10
    /// </summary>
    private static Draft DropMonthInterval(Draft draft, CronDialect dialect) =>
        draft.Spec is { Unit: IntervalUnit.Months, Interval: > 1 and < 12 } spec && PhraseWriter.Months(spec) is { } months
            ? (draft with { Spec = spec with { Interval = 1 } })
            .Because($"\"{PhraseWriter.Interval(spec)}\" and \"{months}\" both say which months to run in, so only \"{months}\" is used for {dialect.Name}.")
            : draft;

    /// <summary>
    /// "every month on monday" is the first Monday, "every month in january" is January 1
    /// </summary>
    private static Draft PickDay(Draft draft, CronDialect dialect)
    {
        var spec = draft.Spec;
        if (spec.Unit is not (IntervalUnit.Months or IntervalUnit.Years) || DayRuleReader.OfMonth(spec).Count > 0)
        {
            return draft;
        }

        var interval = PhraseWriter.Interval(spec);
        if (PhraseWriter.Weekdays(spec) is { } weekdays)
        {
            var first = FirstOf(spec);
            var fitting = DayRelaxer.Fit(first, draft.Build(), dialect);
            return (draft with { Spec = CompileRules.WithoutWeekdays(spec), Day = fitting }).Because(
                $"\"{interval} on {weekdays}\" does not say which one" +
                (fitting == first ? $", so the first is used for {dialect.Name}." : $", and {dialect.Name} cannot pick one."));
        }

        return spec.Unit == IntervalUnit.Months && PhraseWriter.Months(spec) is { } months
            ? draft.Because($"\"{interval} {months}\" does not say which day, so the 1st is used for {dialect.Name}.")
            : draft;
    }

    private static DayRule FirstOf(ScheduleSpec spec) => DayRuleReader.OfWeek(spec)[0].Days switch
    {
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday] => new NearestWeekday(1),
        _ when spec.DayPattern == DayPattern.Weekends => new NthWeekday(DayOfWeek.Saturday, 1),
        _ => new NthWeekday(spec.DayOfWeek ?? spec.DayOfWeekStart ?? spec.DayOfWeekList![0], 1)
    };
}
