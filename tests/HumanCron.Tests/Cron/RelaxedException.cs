using HumanCron.Cron;

namespace HumanCron.Tests.Cron;

/// <summary>
/// A phrase whose rate or spacing differs more than usual, and why that is accepted. Everything it does not mention is
/// still checked.
/// </summary>
/// <param name="Reason">Which rule needs it</param>
/// <param name="Applies">The phrases it covers</param>
internal sealed record RelaxedException(string Reason, Func<AskedPhrase, CronDialect, bool> Applies)
{
    /// <summary>How many dates a year the rule gives, when that is not what the phrase asks. The first exception that knows decides.</summary>
    public Func<AskedPhrase, CronDialect, double>? DatesPerYear { get; private init; }

    /// <summary>Whether it runs more or less often on each date</summary>
    public bool ChangesTimes { get; private init; }

    /// <summary>Whether the longest gap can be longer too</summary>
    public bool LeavesGap { get; private init; }

    public static readonly IReadOnlyList<RelaxedException> All =
    [
        new("Unix has no seconds, so it runs at most every minute",
            (phrase, dialect) => phrase.Unit == "second" && phrase.Count < 60 && dialect.Seconds == SecondsField.None) { ChangesTimes = true },
        new("each named minute or hour runs, however long the interval is",
            (phrase, _) => (phrase.Unit == "second" && phrase.Minutes is not null && phrase.Count >= 60) ||
                           (phrase.Unit is "second" or "minute" && phrase.Hours is { Length: 2 } && phrase.Days * 24 > 1)) { ChangesTimes = true },
        new("a window runs on every day, also when the interval is longer than the window",
            (phrase, _) => phrase.Hours is not null && phrase.Days < 1 && phrase.Days * 24 * 2 > phrase.Hours.Length) { ChangesTimes = true },
        new("a moment after which nothing may run has no run at all, so the whole hour runs",
            (phrase, _) => phrase.RunsPerDate() == 0) { ChangesTimes = true },
        new("a date that never occurs is the last day of its month",
            (phrase, _) => phrase.Says("on february 30") || (phrase.HasRange && !phrase.HasRangeEveryYear)) { DatesPerYear = (_, _) => 1 },
        new("a date runs on that date only, however long the interval is",
            (phrase, _) => phrase.Says("on january 1st") && phrase.Days > 1) { DatesPerYear = (_, _) => 1 },
        new("months without the 31st run on their last day",
            (phrase, _) => phrase.Says("on weekday nearest the 31st", "on the 1st and 31st"))
            { DatesPerYear = (phrase, _) => phrase.DatesPerYearOrReplaced(null, phrase.Says("on the 1st and 31st") ? 2 : 1) },
        new("the 5th Monday is the 28th on Unix, and the last or 4th Monday where a year can miss it",
            (phrase, _) => phrase.Says("on 5th monday"))
        {
            DatesPerYear = (phrase, dialect) => phrase.DatesPerYearOrReplaced(
                dialect.HasNthWeekday ? date => date.DayOfWeek == DayOfWeek.Monday && date.Day > 28 : null, 1)
        },
        new("a range shorter than a week can miss the weekday for a year, and named months or a longer interval leave no other month",
            (phrase, _) => phrase is { RangeLength: > 0 and < 7, Weekdays: not null } &&
                           (phrase.Months is not null || phrase.Days > 300 || (phrase.Unit == "month" && phrase.Count > 1)))
        {
            DatesPerYear = (phrase, dialect) => phrase.Unit is "hour" or "day" && phrase.Days > 1 && phrase.Days % 7 > 0.001
                ? phrase.DatesPerYearInSteps(dialect)
                : phrase.DatesPerYearOnWeekdays(dialect)
        },
        new("skipping days of a range can miss the weekday for a year or a month, so it runs at least once in each named month that has the range",
            (phrase, dialect) => phrase is { HasRange: true, Weekdays: not null, Months: not null, Unit: "hour" or "day", Days: > 1 } &&
                           phrase.Days % 7 > 0.001 && phrase.Dates() is var dates &&
                           (dates.Select(date => date.Year).Distinct().Count() < 28 ||
                            (!dialect.BothDayFieldsMatch && dates.Count / 28d < phrase.MonthsPerYear)))
            { DatesPerYear = (phrase, dialect) => phrase.DatesPerYearInSteps(dialect) },
        new("several years are every year",
            (phrase, _) => phrase.Days > 550)
        {
            DatesPerYear = (phrase, _) => phrase.Unit is "month" or "year"
                ? (phrase with { Count = 1, Unit = "year" }).Dates().Count / 28d
                : phrase.Months?.Length ?? 1
        },
        new("an interval of days or weeks runs at least once in each named month",
            (phrase, _) => phrase.Unit is "hour" or "day" or "week" && phrase.Months is not null && phrase.Days > 31)
            { DatesPerYear = (phrase, _) => phrase.MonthsPerYear * (phrase.Days % 7 < 0.001 ? phrase.Weekdays?.Length ?? 1 : 1) },
        new("an interval of about a month or more keeps its weekday, so 24 days on Monday are the first Monday of every month",
            (phrase, _) => phrase.Days >= 24 && phrase.Unit is "hour" or "day" && phrase.Weekdays is not null && !phrase.HasDate)
            { DatesPerYear = (phrase, dialect) => phrase.DatesPerYearByInterval(dialect) },
        new("the interval is relaxed first and then runs in the range, at least once in each of its months",
            (phrase, _) => phrase.HasRange && phrase.Unit is "hour" or "day" or "week" && phrase.Days > 1 &&
                           (phrase.Unit == "week" || phrase.WholeDays >= phrase.RangeLength) &&
                           // every 24 days of the range is its first day, where every year has that one
                           (phrase.Unit == "week" || phrase.Days % 1 > 0.001 || phrase.Weekdays is not null || !phrase.StepRunsEveryYear) &&
                           // every Monday of the range is what it says
                           !(Math.Abs(phrase.Days - 7) < 0.001 && phrase.Weekdays is not null))
            { DatesPerYear = (phrase, dialect) => phrase.DatesPerYearByInterval(dialect) },
        new("a step uses the same dates in every month, so a range from the 31st on does not start in a shorter one",
            (phrase, _) => phrase.StepsFromAMissingDate) { DatesPerYear = (phrase, _) => phrase.DatesPerYearOnSameDates },
        new("36 hours become 2 days, and the odd dates of a short range can miss Monday for some months",
            (phrase, _) => phrase.HasRange && phrase.Unit == "hour" && phrase.Days is > 1 and < 7 && phrase.Weekdays is not null) { LeavesGap = true }
    ];
}
