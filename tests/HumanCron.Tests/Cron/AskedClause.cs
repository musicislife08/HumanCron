namespace HumanCron.Tests.Cron;

/// <summary>
/// What one clause of a phrase says, written down by hand from its words. Uses no code of the library, so that the sweep
/// cannot share a wrong reading with the relaxer.
/// </summary>
/// <param name="Text">The clause as it is written</param>
internal sealed record AskedClause(string Text)
{
    private static readonly DayOfWeek[] MondayToFriday =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    /// <summary>The dates it allows, or null when it says nothing about dates</summary>
    public Func<DateOnly, bool>? Date { get; private init; }

    public DayOfWeek[]? Weekdays { get; private init; }

    /// <summary>The number of days of a range, which limits other intervals. 0 when it is none.</summary>
    public int RangeLength { get; private init; }

    public int RangeStart { get; private init; }

    public bool IsRange => RangeLength > 0;

    /// <summary>A date such as the 15th or the last Friday</summary>
    public bool IsDate { get; private init; }

    /// <summary>The weekdays that a date such as the last Friday promises</summary>
    public DayOfWeek[]? PromisedWeekdays { get; private init; }

    /// <summary>Words that show that a warning speaks about the promised weekday, and not only about the date</summary>
    public string PromiseName { get; private init; } = "";

    public int[]? Months { get; private init; }

    public int[]? Hours { get; private init; }

    /// <summary>A window that ends on the hour: nothing may run after this time</summary>
    public TimeOnly? End { get; private init; }

    public int[]? Minutes { get; private init; }

    public TimeOnly? Time { get; private init; }

    public int? Year { get; private init; }

    /// <summary>Words that show that a warning speaks about this clause</summary>
    public string[] Names { get; private init; } = [];

    /// <summary>Every clause of <see cref="Matrix.PhraseCombinations"/>, and ranges of days shorter than a week</summary>
    public static readonly IReadOnlyDictionary<string, AskedClause> All = new AskedClause[]
    {
        new("on monday") { Weekdays = [DayOfWeek.Monday], Names = ["Monday"] },
        new("on monday,friday") { Weekdays = [DayOfWeek.Monday, DayOfWeek.Friday], Names = ["Monday,Friday"] },
        new("on weekdays") { Weekdays = MondayToFriday, Names = ["on weekdays"] },
        new("at 9am") { Time = new TimeOnly(9, 0), Names = ["at 9am"] },
        new("at 9:10am") { Time = new TimeOnly(9, 10), Names = ["at 9:10am"] },
        new("at 3:50pm") { Time = new TimeOnly(15, 50), Names = ["at 3:50pm"] },
        new("at minutes 0,30") { Minutes = [0, 30], Names = ["at minutes 0,30"] },
        new("between minutes 10 and 20") { Minutes = [.. Enumerable.Range(10, 11)], Names = ["between minutes 10 and 20"] },
        new("between 45 and 15 of each hour") { Minutes = [.. Enumerable.Range(0, 16), .. Enumerable.Range(45, 15)], Names = ["between 45 and 15"] },
        new("at hours 9,17") { Hours = [9, 17], Names = ["at hours 9,17"] },
        new("between hours 9 and 17") { Hours = [.. Enumerable.Range(9, 9)], Names = ["between hours 9 and 17"] },
        new("between 9am and 5pm") { Hours = [.. Enumerable.Range(9, 9)], End = new TimeOnly(17, 0), Names = ["cannot stop at 5pm"] },
        new("between 10pm and 6am") { Hours = [.. Enumerable.Range(0, 7), 22, 23], End = new TimeOnly(6, 0), Names = ["cannot stop at 6am"] },
        new("between 9am and 9am") { Hours = [9], End = new TimeOnly(9, 0), Names = ["cannot stop at 9am"] },
        new("on the 15th") { IsDate = true, Date = date => date.Day == 15, Names = ["15th"] },
        new("on the 1st and 31st") { IsDate = true, Date = date => date.Day is 1 or 31, Names = ["31st"] },
        new("between the 1st and 7th") { RangeStart = 1, RangeLength = 7, Date = date => date.Day <= 7, Names = ["between the 1st and 7th"] },
        new("between the 25th and 5th") { RangeStart = 25, RangeLength = 12, Date = date => date.Day is >= 25 or <= 5, Names = ["between the 25th and 5th"] },
        new("between the 10th and 12th") { RangeStart = 10, RangeLength = 3, Date = date => date.Day is >= 10 and <= 12, Names = ["between the 10th and 12th"] },
        new("between the 30th and 31st") { RangeStart = 30, RangeLength = 2, Date = date => date.Day >= 30, Names = ["between the 30th and 31st"] },
        new("on last day") { IsDate = true, Date = date => FromTheEnd(date) == 1, Names = ["the last day of the month"] },
        new("on day before last") { IsDate = true, Date = date => FromTheEnd(date) == 2, Names = ["the 2nd to last day"] },
        new("on 29th to last day") { IsDate = true, Date = date => FromTheEnd(date) == 29, Names = ["29th to last day"] },
        new("on last weekday")
        {
            IsDate = true, Date = IsLastWeekday, Names = ["the last weekday of the month"],
            PromisedWeekdays = MondayToFriday, PromiseName = "the last weekday of the month"
        },
        new("on last friday")
        {
            IsDate = true, Date = date => date.DayOfWeek == DayOfWeek.Friday && FromTheEnd(date) <= 7, Names = ["the last Friday"],
            PromisedWeekdays = [DayOfWeek.Friday], PromiseName = "the last Friday"
        },
        new("on 5th monday")
        {
            IsDate = true, Date = date => date.DayOfWeek == DayOfWeek.Monday && date.Day > 28, Names = ["5th Monday"],
            PromisedWeekdays = [DayOfWeek.Monday], PromiseName = "cannot run on the 5th Monday"
        },
        new("on weekday nearest the 31st")
        {
            IsDate = true, Date = date => DateTime.DaysInMonth(date.Year, date.Month) == 31 && IsLastWeekday(date), Names = ["without a 31st", "on the weekday nearest the 31st"],
            PromisedWeekdays = MondayToFriday, PromiseName = "cannot run on the weekday nearest the 31st"
        },
        new("on january 1st") { IsDate = true, Date = date => date.Day == 1, Months = [1], Names = ["january 1st"] },
        new("on february 30") { IsDate = true, Date = _ => false, Months = [2], Names = ["no 30th in February"] },
        new("in january") { Months = [1], Names = ["in january"] },
        new("in january,april") { Months = [1, 4], Names = ["in january,april"] },
        new("between june and august") { Months = [6, 7, 8], Names = ["between june and august"] },
        new("in year 2027") { Year = 2027, Names = ["in the year 2027"] }
    }.ToDictionary(clause => clause.Text);

    private static int FromTheEnd(DateOnly date) => DateTime.DaysInMonth(date.Year, date.Month) - date.Day + 1;

    private static bool IsLastWeekday(DateOnly date) =>
        MondayToFriday.Contains(date.DayOfWeek) &&
        Enumerable.Range(1, FromTheEnd(date) - 1).All(later => !MondayToFriday.Contains(date.AddDays(later).DayOfWeek));
}
