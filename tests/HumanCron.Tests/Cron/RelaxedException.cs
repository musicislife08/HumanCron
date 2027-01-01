using HumanCron.Cron;

namespace HumanCron.Tests.Cron;

/// <summary>
/// A phrase whose rate or spacing differs more than usual, and why that is accepted
/// </summary>
/// <param name="Reason">Which rule needs it</param>
/// <param name="Applies">The phrases it covers</param>
/// <param name="DatesPerYear">How many dates a year the rule gives instead, or null when it gives no number to check</param>
/// <param name="LeavesGap">Whether the longest gap can be longer too</param>
internal sealed record RelaxedException(
    string Reason, Func<AskedPhrase, CronDialect, bool> Applies, Func<AskedPhrase, double>? DatesPerYear = null,
    bool LeavesGap = false)
{
    public static readonly IReadOnlyList<RelaxedException> All =
    [
        new("Unix has no seconds, so it runs at most every minute",
            (phrase, dialect) => phrase.Unit == "second" && phrase.Count < 60 && dialect.Seconds == SecondsField.None),
        new("several years are every year, and everything runs at least once a year",
            (phrase, _) => phrase.Days > 550 || (phrase.Months is not null && phrase.Days * 12 / phrase.Months.Length > 365)),
        new("an interval of about a month or more keeps its weekday, so 24 days on Monday are the first Monday of every month",
            (phrase, _) => phrase.Days >= 24 && phrase.Unit is "hour" or "day" && phrase.Weekdays is not null && !phrase.HasDate,
            phrase => phrase.DatesPerYearByInterval()),
        new("the interval is relaxed first and then runs in the range, at least once in each of its months",
            (phrase, _) => phrase.HasRange && (phrase.Unit == "week" || phrase.Days >= phrase.RangeLength) && phrase.Unit is "hour" or "day" or "week",
            phrase => phrase.DatesPerYearByInterval()),
        new("36 hours become 2 days, and the odd dates of a short range can miss Monday for some months",
            (phrase, _) => phrase.HasRange && phrase.Unit == "hour" && phrase.Days is > 1 and < 7 && phrase.Weekdays is not null,
            phrase => phrase.Dates().Count / 28d, LeavesGap: true),
        new("each named minute or hour runs, however long the interval is",
            (phrase, _) => (phrase.Unit == "second" && phrase.Minutes is not null && phrase.Count >= 60) ||
                           (phrase.Unit is "second" or "minute" && phrase.Hours is { Length: 2 } && phrase.Days * 24 > 1)),
        new("a window runs on every day, also when the interval is longer than the window",
            (phrase, _) => phrase.Hours is not null && phrase.Days < 1 && phrase.Days * 24 * 2 > phrase.Hours.Length),
        new("dates and moments that never occur run on the closest one",
            (phrase, _) => phrase.Clauses.Any(clause => clause.Text == "on february 30") || phrase.RunsPerDate() == 0),
        new("months without the 31st run on their last day",
            (phrase, _) => phrase.Clauses.Any(clause => clause.Text is "on weekday nearest the 31st" or "on the 1st and 31st")),
        new("the 5th Monday is the 28th on Unix, and the last or 4th Monday where a year can miss it",
            (phrase, _) => phrase.Clauses.Any(clause => clause.Text == "on 5th monday")),
        new("a date runs on that date only, however short or long the interval is",
            (phrase, _) => phrase.Clauses.Any(clause => clause.Text == "on january 1st") && phrase.Days > 1),
    ];
}
