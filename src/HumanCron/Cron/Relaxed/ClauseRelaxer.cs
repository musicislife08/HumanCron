using HumanCron.Cron.Days;
using HumanCron.Models.Internal;
using HumanCron.Utilities;
using System.Linq;

namespace HumanCron.Cron.Relaxed;

/// <summary>
/// Settles what a phrase says twice or leaves open: a date and a weekday, or a month without a day
/// </summary>
internal static class ClauseRelaxer
{
    /// <param name="draft">The phrase with the changes so far</param>
    /// <param name="asked">The phrase as it was written, for the messages</param>
    /// <param name="dialect">Where it runs</param>
    public static Draft Relax(Draft draft, ScheduleSpec asked, CronDialect dialect)
    {
        draft = SettleWeekday(draft, dialect);
        draft = DropUnusedTime(draft, dialect);
        draft = DropMonthInterval(draft, dialect);
        return PickDay(draft, asked, dialect);
    }

    /// <summary>
    /// The last day of a year is in December, while cron fills in January
    /// </summary>
    public static Draft FillInDecember(Draft draft, ScheduleSpec asked, CronDialect dialect) =>
        draft.Day is null && CompileRules.NeedsMonth(draft.Spec)
            ? (draft with { Spec = draft.Spec with { Month = new MonthSpecifier.Single(12) } })
            .Because($"\"{PhraseWriter.Interval(asked)} {PhraseWriter.Day(asked)}\" does not say which month, so {dialect.Name} uses December.")
            : draft;

    /// <summary>
    /// A date wins over a weekday. Inside a range of days a weekday means both, which <see cref="DayRangeRelaxer"/> works out.
    /// </summary>
    private static Draft SettleWeekday(Draft draft, CronDialect dialect)
    {
        if (PhraseWriter.Day(draft.Spec) is not { } day || PhraseWriter.Weekdays(draft.Spec) is not { } weekdays)
        {
            return draft;
        }

        return draft.Spec.DayStart is null
            ? (draft with { Spec = CompileRules.WithoutWeekdays(draft.Spec) })
            .Because($"\"{day}\" and \"on {weekdays}\" both say which day to run, so {dialect.Name} uses only \"{day}\".")
            : draft;
    }

    /// <summary>
    /// How a weekday in a range of days was read, or null when the phrase has no such thing. Needs the final schedule, but
    /// whether the range has the weekday is decided from the phrase.
    /// </summary>
    public static string? DescribeWeekdayInRange(ScheduleSpec asked, CronSchedule final, CronDialect dialect)
    {
        if (asked.DayStart is null || PhraseWriter.Day(asked) is not { } day || PhraseWriter.Weekdays(asked) is not { } weekdays)
        {
            return null;
        }

        var months = final.Months.Values(1, 12);
        var inMonths = months.Count == 12 ? "" : $" in {PhraseText.JoinWithAnd(months.Select(PhraseText.MonthName).ToList())}";
        var both = $"\"on {weekdays}\" and \"{IntervalRelaxer.WithoutEachMonth(day)}\" both say which day to run";

        return !dialect.BothDayFieldsMatch ? $"{both}. {dialect.Name} cannot combine them, so it uses dates only."
            : final.Day is WeekdaysOnDates ? $"{both}, so {dialect.Name} runs on the days that are both."
            : DayRangeRelaxer.HasWeekdayEveryYear(asked, final) ? $"{both}, but all days that are both would be too often, so {dialect.Name} uses a date."
            : $"{both}, but in some years no day{inMonths} is both, so {dialect.Name} cannot keep to both.";
    }

    /// <summary>
    /// "every hour at minutes 0,30 at 9am" and "every hour at 9am": the interval says how often, so the time goes
    /// </summary>
    private static Draft DropUnusedTime(Draft draft, CronDialect dialect)
    {
        var spec = draft.Spec;
        if (CompileRules.HasTimeWithoutEffect(spec))
        {
            return (draft with { Spec = spec with { TimeOfDay = null } })
                .Because($"{CompileRules.DescribeTimeWithoutEffect(spec)}, so {dialect.Name} leaves out \"{PhraseWriter.Time(spec)}\".");
        }

        return CompileRules.LeavesHourOpen(spec)
            ? (draft with { Spec = spec with { TimeOfDay = null } })
            .Because($"\"{PhraseWriter.Interval(spec)}\" and \"{PhraseWriter.Time(spec)}\" do not say whether to run only in that hour, so {dialect.Name} runs in every hour.")
            : draft;
    }

    /// <summary>
    /// "every 3 months on april 10" is every April 10
    /// </summary>
    private static Draft DropMonthInterval(Draft draft, CronDialect dialect) =>
        CompileRules.ChoosesMonthsTwice(draft.Spec) && PhraseWriter.Months(draft.Spec) is { } months
            ? (draft with { Spec = draft.Spec with { Interval = 1 } })
            .Because($"\"{PhraseWriter.Interval(draft.Spec)}\" and \"{months}\" both say which months to run in, so {dialect.Name} uses only \"{months}\".")
            : draft;

    /// <summary>
    /// "every month on monday" is the first Monday, "every month in january" is January 1
    /// </summary>
    private static Draft PickDay(Draft draft, ScheduleSpec asked, CronDialect dialect)
    {
        var spec = draft.Spec;
        if (spec.Unit is not (IntervalUnit.Months or IntervalUnit.Years) || DayRuleReader.OfMonth(spec).Count > 0)
        {
            return draft;
        }

        var interval = PhraseWriter.Interval(asked);
        if (PhraseWriter.Weekdays(spec) is { } weekdays)
        {
            var first = IntervalRelaxer.FirstOf(spec);
            var fitting = DayRelaxer.Fit(first, draft.Build(), dialect);
            return (draft with { Spec = CompileRules.WithoutWeekdays(spec), Day = fitting }).Because(
                $"\"{interval} on {weekdays}\" does not say which one" +
                (fitting == first ? $", so {dialect.Name} uses the first." : $", and {dialect.Name} cannot pick one."));
        }

        return spec.Unit == IntervalUnit.Months && PhraseWriter.Months(spec) is { } months
            ? draft.Because($"\"{interval} {months}\" does not say which day, so {dialect.Name} uses the 1st.")
            : draft;
    }
}
