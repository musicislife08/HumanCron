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

    /// <summary>The interval in whole days, for one of more than a day: 36 hours are 2 days, 60 hours are 3</summary>
    public int WholeDays => (int)Math.Round(Days, MidpointRounding.AwayFromZero);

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

    private IReadOnlyList<DateOnly>? _dates;

    // A changed copy has other dates, so it must not take over the counted ones
    private AskedPhrase(AskedPhrase original)
    {
        (Count, Unit, Clauses, UsesSameDates) = (original.Count, original.Unit, original.Clauses, original.UsesSameDates);
    }

    /// <summary>
    /// Whether a step through a range that goes past the end of a month has the same dates in every month, as if all had 31 days. That is not what the words
    /// ask, but what a scheduler can do instead.
    /// </summary>
    private bool UsesSameDates { get; init; }

    /// <summary>
    /// The dates with a run, counted once
    /// </summary>
    public IReadOnlyList<DateOnly> Dates() => _dates ??= [.. EveryDay.Where(date => Counts(date) && IsAllowed(date))];

    /// <summary>
    /// How many dates a year when the interval says how often, and a range or weekday only says on which days: every 4 weeks
    /// is 12 or 13 times a year, whatever days it runs on
    /// </summary>
    public double DatesPerYearByInterval(CronDialect dialect)
    {
        var months = Months is null ? Math.Max(1, Days / (365.2425 / 12)) : 1;
        var runMonths = Months ?? [.. Enumerable.Range(1, 12)];
        var isWholeWeeks = Days % 7 < 0.001;

        // Weeks run on all of their weekdays, other intervals on one
        var weekdays = isWholeWeeks ? Weekdays?.Length ?? 1 : 1;
        if (!HasRange)
        {
            return runMonths.Length / months * weekdays;
        }

        var allowed = EveryDay.Where(date => runMonths.Contains(date.Month) && IsInRange(date)).ToList();
        if (Weekdays is not null && RangeLength < 7)
        {
            // Such a range does not have the weekday in every month. Unix loses the weekday anyway, so there a month counts
            // when it has any of them.
            return isWholeWeeks ? allowed.Count(IsOnWeekday) / 28d / months
                : dialect.BothDayFieldsMatch ? allowed.Count(date => date.DayOfWeek == Weekdays[0]) / 28d / months
                : CountMonths(allowed.Where(IsOnWeekday)) / 28d / months;
        }

        // Once in each month that has a day of the range. 36 hours become 2 days first.
        var monthsInRange = CountMonths(allowed);
        return Math.Max(monthsInRange, (double)allowed.Count / WholeDays) / 28d / months * weekdays;
    }

    /// <summary>
    /// How many dates a year when some dates are replaced in every month that lacks them
    /// </summary>
    /// <param name="isDate">The dates that stay where every year has one of them</param>
    /// <param name="replaced">How many dates each month has otherwise</param>
    public double DatesPerYearOrReplaced(Func<DateOnly, bool>? isDate, double replaced)
    {
        var months = RunMonths;
        var dates = isDate is null ? [] : EveryDay.Where(date => months.Contains(date.Month) && isDate(date)).ToList();
        return dates.Select(date => date.Year).Distinct().Count() == 28 ? dates.Count / 28d : MonthsPerYear * replaced;
    }

    /// <summary>
    /// How many dates a year for every weekday in a range. When some year has none, it runs on dates at the same rate, but at
    /// least once in each month that has the range.
    /// </summary>
    public double DatesPerYearOnWeekdays(CronDialect dialect)
    {
        var both = CountDaysThatAreBoth([.. RunMonths], out var everyYear) / 28d;
        return dialect.BothDayFieldsMatch && everyYear ? both : Math.Max(MonthsPerYear, both);
    }

    /// <summary>
    /// How many dates a year for an interval of some days on a weekday in a range. It counts whole days from the start of
    /// the range, so 36 hours are 2 days first. An interval as long as the range keeps one weekday.
    /// </summary>
    public double DatesPerYearInSteps(CronDialect dialect)
    {
        var range = Clauses.First(clause => clause.IsRange);
        var step = this with { Count = WholeDays, Unit = "day", UsesSameDates = true };
        if (step.Count >= RangeLength)
        {
            return RangeLength >= 7 ? MonthsPerYear : DatesPerYearOrReplaced(
                dialect.BothDayFieldsMatch ? date => range.Date!(date) && date.DayOfWeek == Weekdays![0] : null, 1);
        }

        var perYear = step.Dates().Count / 28d;
        return dialect.BothDayFieldsMatch && step.StepRunsEveryYear ? perYear : Math.Max(FewestDatesPerYear(dialect), perYear);
    }

    /// <summary>
    /// How often a weekday in a range runs at least, when skipping days of the range leaves a year without it: on all such
    /// days or on those of the first weekday, when every year has one, or on a date in each month that has the range
    /// </summary>
    private double FewestDatesPerYear(CronDialect dialect)
    {
        var fewest = MonthsPerYear;
        foreach (var phrase in dialect.BothDayFieldsMatch ? [this, OnFirstWeekday] : Array.Empty<AskedPhrase>())
        {
            var both = phrase.CountDaysThatAreBoth([.. RunMonths], out var everyYear) / 28d;
            fewest = everyYear ? Math.Min(fewest, both) : fewest;
        }

        return fewest;
    }

    private AskedPhrase OnFirstWeekday =>
        this with { Clauses = [.. Clauses.Select(clause => clause.Weekdays is null ? clause : clause with { Weekdays = [clause.Weekdays[0]] })] };

    /// <summary>
    /// Whether every year has one of the days that an interval of whole days counts from the start of the range
    /// </summary>
    public bool StepRunsEveryYear => Dates().Select(date => date.Year).Distinct().Count() == 28;

    /// <summary>
    /// In how many of its months a year it can run: February never has a day between the 30th and 31st. At least one,
    /// because something else runs when no month can.
    /// </summary>
    public double MonthsPerYear
    {
        get
        {
            var months = RunMonths;
            return HasRange ? Math.Max(1, CountMonths(EveryDay.Where(date => months.Contains(date.Month) && IsInRange(date))) / 28d) : months.Count;
        }
    }

    /// <summary>
    /// The named months in which the range has a day, at least in some years
    /// </summary>
    public IReadOnlyList<int> NamedMonthsInRange =>
        Months is null ? [] : [.. Months.Where(month => EveryDay.Any(date => date.Month == month && IsInRange(date)))];

    /// <summary>
    /// The named months that the phrase reaches. Every 14 days from January 30 has nothing in February.
    /// </summary>
    public IReadOnlyList<int> NamedMonthsWithRuns =>
        StepsThroughDates && Weekdays is null ? [.. NamedMonthsInRange.Intersect(Dates().Select(date => date.Month))] : NamedMonthsInRange;

    private bool StepsThroughDates => HasRange && ((Unit == "day" && Count > 1) || (Unit == "hour" && Count > 24 && Count % 24 == 0));

    /// <summary>
    /// Whether it counts days from a date that some months do not have, and on past the end of the month. Then the range starts on the 1st instead.
    /// </summary>
    public bool StepsFromAMissingDate => StepsThroughDates && Weekdays is null && Clauses.First(clause => clause.IsRange) is { RangeStart: > 28 and var start, RangeLength: var length } && start + length - 1 > 31;

    /// <summary>
    /// How many dates a year with the same dates in every month
    /// </summary>
    public double DatesPerYearOnSameDates => (this with { UsesSameDates = true }).Dates().Count / 28d;

    private bool? _hasRangeEveryYear;

    /// <summary>
    /// Whether every year has a day of the range in the months that the phrase names
    /// </summary>
    public bool HasRangeEveryYear => _hasRangeEveryYear ??=
        EveryDay.Where(date => (Months?.Contains(date.Month) ?? true) && IsInRange(date)).Select(date => date.Year).Distinct().Count() == 28;

    public bool IsInRange(DateOnly date) => Clauses.First(clause => clause.IsRange).Date!(date);

    private bool IsOnWeekday(DateOnly date) => Weekdays!.Contains(date.DayOfWeek);

    private static int CountMonths(IEnumerable<DateOnly> dates) => dates.Select(date => date.Year * 12 + date.Month).Distinct().Count();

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
        var dates = EveryDay.Where(date =>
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
        return LongestGap([.. EveryDay.Where(date =>
            months.Contains(date.Month) && IsAllowed(date) && (!onOneWeekday || date.DayOfWeek == (Weekdays?[0] ?? date.DayOfWeek)))]);
    }

    public static int LongestGap(IReadOnlyList<DateOnly> dates) =>
        dates.Zip(dates.Skip(1), (first, second) => second.DayNumber - first.DayNumber).DefaultIfEmpty(0).Max();

    private static readonly DateOnly[] EveryDay =
        [.. Enumerable.Range(First.DayNumber, Last.DayNumber - First.DayNumber + 1).Select(DateOnly.FromDayNumber)];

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
            // Hours become whole days first, with a weekday in DatesPerYearInSteps: 36 hours are 2 days, 60 hours are 3
            "hour" when HasRange && Weekdays is null && Count > 24 && WholeDays < RangeLength => StepsThroughTheRange(date, WholeDays),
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
    /// "every 3 days between the 25th and 5th" counts from each 25th: April 25, 28, May 1 and 4. When a month has no such day, the range starts with
    /// the next one that exists, so that between the 31st and 5th starts on May 1.
    /// </summary>
    private bool StepsThroughTheRange(DateOnly date, int days)
    {
        var start = Clauses.First(clause => clause.IsRange).RangeStart;
        if (UsesSameDates)
        {
            return (date.Day - start + 31) % 31 % days == 0;
        }

        var month = new DateOnly(date.Year, date.Month, 1);
        if (date.Day < start)
        {
            month = month.AddMonths(-1);
        }

        return (date.DayNumber - month.AddDays(start - 1).DayNumber) % days == 0;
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
