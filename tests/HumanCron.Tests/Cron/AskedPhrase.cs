using HumanCron.Cron;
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

    public static AskedPhrase Read(string interval, params string[] texts)
    {
        var words = interval.Split(' ');
        List<AskedClause> clauses = [.. texts.Where(text => text != "").Select(text => AskedClause.All[text])];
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
    public IReadOnlyList<DateOnly> Dates() => [.. EveryDate().Where(date => Counts(date) && IsAllowed(date))];

    /// <summary>
    /// How many dates a year when the interval says how often, and a range or weekday only says on which days: every 4 weeks
    /// is 12 or 13 times a year, whatever days it runs on
    /// </summary>
    public double DatesPerYearByInterval(CronDialect dialect)
    {
        var months = Math.Max(1, Days / (365.2425 / 12));
        var timesInRange = HasRange ? Math.Max(1, RangeLength / Math.Round(Days)) : 1; // 36 hours become 2 days first
        var isWholeWeeks = Days % 7 < 0.001;

        // Weeks run on all of their weekdays, other intervals on one. A range shorter than a week does not have it in every
        // month. Less than a week is on Unix limited by how often all of the weekdays occur.
        var weekdays = isWholeWeeks ? Weekdays?.Length ?? 1 : 1;
        var isShort = Weekdays is not null && RangeLength is > 0 and < 7;
        var share = !isShort ? weekdays
            : Days < 7 && !dialect.BothDayFieldsMatch ? Math.Min(1, RangeLength * Weekdays!.Length / 7d)
            : weekdays * RangeLength / 7d;
        return (Months?.Length ?? 12 / months) * timesInRange * share;
    }

    /// <summary>
    /// How many dates a year when some dates are replaced in every month that lacks them
    /// </summary>
    /// <param name="isDate">The dates that stay where every year has one of them</param>
    /// <param name="replaced">How many dates each month has otherwise</param>
    public double DatesPerYearOrReplaced(Func<DateOnly, bool>? isDate, double replaced)
    {
        var months = RunMonths;
        var dates = isDate is null ? [] : EveryDate().Where(date => months.Contains(date.Month) && isDate(date)).ToList();
        return dates.Select(date => date.Year).Distinct().Count() == 28 ? dates.Count / 28d : months.Count * replaced;
    }

    /// <summary>
    /// How many dates a year for an interval of some days on a weekday in a range shorter than a week, at least one. An
    /// interval as long as the range keeps one weekday. Unix cannot skip one of the months.
    /// </summary>
    public double DatesPerYearInShortRange(CronDialect dialect)
    {
        var range = Clauses.First(clause => clause.IsRange);
        var runsOnce = Math.Round(Days) >= RangeLength;
        if (runsOnce)
        {
            return DatesPerYearOrReplaced(
                dialect.BothDayFieldsMatch ? date => range.Date!(date) && date.DayOfWeek == Weekdays![0] : null, 1);
        }

        // Counted from the start of the range: every 2 days from the 10th to the 12th are 2 of 3 days
        var counted = Math.Ceiling(RangeLength / Math.Round(Days)) / RangeLength;
        var perYear = CountDaysThatAreBoth([.. RunMonths], out var everyYear) / 28d * counted;

        // A date runs in each of the months
        return dialect.BothDayFieldsMatch && everyYear ? Math.Max(1, perYear) : Math.Max(RunMonths.Count, perYear);
    }

    /// <summary>
    /// The months it runs in, once the interval is one that cron has: every 5 months is January, June and November
    /// </summary>
    private IReadOnlyList<int> RunMonths =>
        Months is not null ? Months
        : Days > 300 ? [1]
        : Unit == "month" ? [.. Enumerable.Range(0, 12).Where(month => month % Count == 0).Select(month => month + 1)]
        : [.. Enumerable.Range(1, 12)];

    /// <summary>
    /// Whether the range has the weekday in these months of every year, and how many such days there are in all years
    /// </summary>
    public int CountDaysThatAreBoth(IReadOnlyCollection<int> months, out bool everyYear)
    {
        var range = Clauses.First(clause => clause.IsRange);
        var dates = EveryDate().Where(date =>
            months.Contains(date.Month) && range.Date!(date) && Weekdays!.Contains(date.DayOfWeek)).ToList();
        everyYear = dates.Select(date => date.Year).Distinct().Count() == 28;
        return dates.Count;
    }

    public int RangeLength => Clauses.FirstOrDefault(clause => clause.IsRange)?.RangeLength ?? 0;

    public bool Says(params string[] clauses) => Clauses.Any(clause => clauses.Contains(clause.Text));

    /// <summary>
    /// The longest gap between two dates that the clauses allow in the months it runs in
    /// </summary>
    /// <param name="onOneWeekday">Whether only the first of several weekdays counts</param>
    public int LongestGapOfClauses(bool onOneWeekday)
    {
        var months = RunMonths;
        return LongestGap([.. EveryDate().Where(date =>
            months.Contains(date.Month) && IsAllowed(date) && (!onOneWeekday || date.DayOfWeek == (Weekdays?[0] ?? date.DayOfWeek)))]);
    }

    public static int LongestGap(IReadOnlyList<DateOnly> dates) =>
        dates.Zip(dates.Skip(1), (first, second) => second.DayNumber - first.DayNumber).DefaultIfEmpty(0).Max();

    private static IEnumerable<DateOnly> EveryDate() =>
        Enumerable.Range(First.DayNumber, Last.DayNumber - First.DayNumber + 1).Select(DateOnly.FromDayNumber);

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
            // 12 months are a year
            "month" when Months is not null => (date.Year - First.Year) % (Count / 12) == 0 && (NamesDays || date.Day == 1),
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
        var start = Clauses.First(clause => clause.IsRange).RangeStart;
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
