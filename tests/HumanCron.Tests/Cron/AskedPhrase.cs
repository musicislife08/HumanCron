using System.Globalization;

namespace HumanCron.Tests.Cron;

/// <summary>
/// When a phrase asks to run, counted out day by day from its words. An interval counts on from January 1, 2000, and
/// every clause only lets some of those days through.
/// </summary>
/// <param name="Count">2 for "every 2 weeks"</param>
/// <param name="Unit">"second" to "year"</param>
/// <param name="Clauses">What limits it</param>
internal sealed record AskedPhrase(int Count, string Unit, IReadOnlyList<AskedClause> Clauses)
{
    public static readonly DateOnly First = new(2000, 1, 1);
    public static readonly DateOnly Last = new(2027, 12, 31);

    private static readonly string[] Units = ["second", "minute", "hour", "day", "week", "month", "year"];

    public string Interval => Count == 1 ? $"every {Unit}" : $"every {Count} {Unit}s";

    public bool HasRange => Clauses.Any(clause => clause.IsRange);

    public bool HasDate => Clauses.Any(clause => clause.IsDate);

    public DayOfWeek[]? Weekdays => Clauses.FirstOrDefault(clause => clause.Weekdays is not null)?.Weekdays;

    public int[]? Months => Clauses.FirstOrDefault(clause => clause.Months is not null)?.Months;

    public int[]? Hours => Clauses.FirstOrDefault(clause => clause.Hours is not null)?.Hours;

    public int[]? Minutes => Clauses.FirstOrDefault(clause => clause.Minutes is not null)?.Minutes;

    public TimeOnly? End => Clauses.FirstOrDefault(clause => clause.End is not null)?.End;

    /// <summary>The length of the interval in days</summary>
    public double Days => Count * Unit switch
    {
        "second" => 1 / 86400d,
        "minute" => 1 / 1440d,
        "hour" => 1 / 24d,
        "day" => 1,
        "week" => 7,
        "month" => 365.2425 / 12,
        _ => 365.2425
    };

    public static AskedPhrase Read(string interval, string first, string second)
    {
        var words = interval.Split(' ');
        List<AskedClause> clauses = [.. new[] { first, second }.Where(text => text != "").Select(text => AskedClause.All[text])];
        if (interval == "every monday")
        {
            return new AskedPhrase(1, "week", [AskedClause.All["on monday"], .. clauses]);
        }

        return words.Length == 2
            ? new AskedPhrase(1, words[1], clauses)
            : new AskedPhrase(int.Parse(words[1], CultureInfo.InvariantCulture), words[2].TrimEnd('s'), clauses);
    }

    /// <summary>
    /// The dates with a run
    /// </summary>
    public IReadOnlyList<DateOnly> Dates()
    {
        List<DateOnly> dates = [];
        for (var date = First; date <= Last; date = date.AddDays(1))
        {
            if (Counts(date) && IsAllowed(date))
            {
                dates.Add(date);
            }
        }

        return dates;
    }

    /// <summary>
    /// How many dates a year when the interval says how often, and a range or weekday only says on which days: every 4 weeks
    /// is 12 or 13 times a year, whatever days it runs on
    /// </summary>
    public double DatesPerYearByInterval()
    {
        var months = Math.Max(1, Days / (365.2425 / 12));
        var timesInRange = HasRange ? Math.Max(1, RangeLength / Days) : 1;
        var isWholeWeeks = Days % 7 < 0.001;
        return (Months?.Length ?? 12 / months) * timesInRange * (isWholeWeeks ? Weekdays?.Length ?? 1 : 1);
    }

    public int RangeLength => Clauses.Any(clause => clause.Text.Contains("25th", StringComparison.Ordinal)) ? 12 : 7;

    /// <summary>
    /// The average number of runs on a date with runs
    /// </summary>
    public double RunsPerDate()
    {
        var hours = Hours?.Length ?? 24;
        if (End is not null && Runs(inside: true))
        {
            hours--; // nothing runs in the closing hour
        }

        return Array.IndexOf(Units, Unit) switch
        {
            0 => hours * (Minutes?.Length ?? 60) * 60d / Count,
            // "every 5 minutes between 45 and 15 of each hour" starts at minute 45 of every hour
            1 when Clauses.Any(clause => clause.Text.StartsWith("between", StringComparison.Ordinal) && clause.Minutes is not null) =>
                hours * Math.Ceiling((double)Minutes!.Length / Count),
            1 => hours * (Minutes?.Length ?? 60) / (double)Count,
            2 when Count >= 24 => Minutes?.Length ?? 1,
            // "every 2 hours between 9am and 5pm" starts at 9am of every day
            2 when Hours is { Length: not 2 } => Math.Ceiling((double)hours / Count) * (Minutes?.Length ?? 1),
            2 => hours * (Minutes?.Length ?? 1) / (double)Count,
            _ => (Hours is null ? 1 : hours) * (Minutes?.Length ?? 1)
        };
    }

    /// <summary>
    /// Whether it can run after the first moment of an hour
    /// </summary>
    private bool Runs(bool inside) => inside == (Minutes is not null || Unit == "second" || (Unit == "minute" && Count % 60 != 0));

    /// <summary>
    /// Whether the interval reaches this date
    /// </summary>
    private bool Counts(DateOnly date)
    {
        var day = date.DayNumber - First.DayNumber;
        var week = (date.DayNumber - new DateOnly(1999, 12, 26).DayNumber) / 7; // a Sunday
        var month = (date.Year - First.Year) * 12 + date.Month - 1;
        return Unit switch
        {
            // Whole weeks on a weekday count from that weekday
            "hour" or "day" when Weekdays is not null && Days % 7 < 0.001 => week % (int)Math.Round(Days / 7) == 0,
            "hour" when HasRange && Count % 24 == 0 => StepsThroughTheRange(date, Count / 24),
            "hour" when Count >= 24 => day * 24 / Count != (day * 24 + 23) / Count || day * 24 % Count == 0,
            "day" when HasRange => StepsThroughTheRange(date, Count),
            "day" => day % Count == 0,
            // Whole weeks without a weekday are once in those weeks
            "week" => week % Count == 0 && (Weekdays is not null || date.DayOfWeek == DayOfWeek.Sunday),
            // Months that are named replace the count, "every 3 months on april 10" is every April 10
            "month" when Months is not null && Count < 12 => NamesDays || date.Day == 1,
            "month" => month % Count == 0 && (NamesDays || date.Day == 1),
            "year" => (date.Year - First.Year) % Count == 0 && (Months is not null || date.Month == 1) && (NamesDays || date.Day == 1),
            _ => true
        };
    }

    /// <summary>
    /// "every 3 days between the 25th and 5th" counts from the 25th of every month
    /// </summary>
    private bool StepsThroughTheRange(DateOnly date, int days)
    {
        var start = Clauses.Any(clause => clause.Text.Contains("25th", StringComparison.Ordinal)) ? 25 : 1;
        return (date.Day - start + 31) % 31 % days == 0;
    }

    /// <summary>
    /// A plain weekday does not say which one of a month, so a month or year runs once
    /// </summary>
    private bool NamesDays => HasRange || HasDate;

    private bool IsAllowed(DateOnly date) =>
        (Months is null || Months.Contains(date.Month)) &&
        Clauses.All(clause => clause.Date is null || clause.Date(date)) &&
        // A date wins over a weekday
        (Weekdays is null || HasDate || (Unit is "month" or "year" && !HasRange) || Weekdays.Contains(date.DayOfWeek));
}
