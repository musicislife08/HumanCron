using HumanCron.Cron;
using HumanCron.Cron.Days;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using HumanCron.Tests.Engines;
using HumanCron.Tests.Matrix;
using NodaTime;
using System.Collections.Concurrent;

namespace HumanCron.Tests.Cron;

/// <summary>
/// The promise of relaxed mode, for every phrase that the parser accepts there
/// </summary>
[TestFixture]
[Parallelizable(ParallelScope.Children)]
public class RelaxedSweepTests
{
    private static readonly CronDialect[] Dialects = [CronDialect.Unix, CronDialect.NCrontab, CronDialect.Hangfire];
    private static readonly LocalDateTime From = new(2027, 1, 5, 12, 0);

    private static readonly string[] RowPhrases =
    [
        .. new[]
        {
            PhraseRows.Documented, PhraseRows.QuartzAndHangfireOnly, PhraseRows.QuartzOnly, PhraseRows.Seconds, PhraseRows.ExactOrRefused,
            PhraseRows.PhoenixUserOnUtcServer, PhraseRows.NotUnderstood, PhraseRows.NotSupportedByTarget, PhraseRows.CalendarIntervals
        }.SelectMany(rows => rows).Select(row => row[0])
    ];

    /// <summary>
    /// The clauses of <see cref="PhraseCombinations"/>, and ranges that do not have every weekday
    /// </summary>
    private static readonly string[] Clauses = [.. PhraseCombinations.Clauses, "between the 10th and 12th", "between the 30th and 31st"];

    /// <summary>
    /// Only for <see cref="Triples"/>. Without a range, this step on a Monday can leave 84 days between two runs.
    /// </summary>
    private const string OnlyWithRanges = "every 5 days";

    /// <summary>
    /// Only for <see cref="Triples"/> without a weekday, where hours count as whole days
    /// </summary>
    private const string OnlyWithoutWeekdays = "every 60 hours";

    private static readonly string[] Intervals = [.. PhraseCombinations.Intervals, "every 3 days", OnlyWithRanges, OnlyWithoutWeekdays];

    /// <summary>
    /// A weekday, a range of days and months together: only three clauses show a weekday or a date that is missing in some
    /// of the months. Ranges that wrap from the 29th to 31st have dates that February or April do not.
    /// </summary>
    private static readonly string[][] Triples =
    [
        .. from weekday in new[] { "", "on monday", "on monday,friday", "on weekdays" }
        from range in new[]
        {
            "between the 1st and 7th", "between the 25th and 5th", "between the 10th and 12th", "between the 30th and 31st",
            "between the 29th and 2nd", "between the 30th and 3rd", "between the 31st and 2nd", "between the 31st and 5th"
        }
        from months in new[] { "", "in january", "in february", "in april", "in january,february", "in january,april", "between june and august" }
        select new[] { weekday, range, months }
    ];

    private static readonly string[][] Combinations =
        [.. from first in Clauses from second in Clauses select new[] { first, second }, .. Triples];

    private static string[][] CombinationsOf(string interval) => interval switch
    {
        OnlyWithRanges => Triples,
        OnlyWithoutWeekdays => [.. Triples.Where(clauses => clauses[0] == "")],
        _ => Combinations
    };

    private static ScheduleSpec? Parse(string phrase) =>
        new NaturalLanguageParser().Parse(phrase, new ScheduleParserOptions { TimeZone = DateTimeZone.Utc, Mode = TranslationMode.Relaxed })
            is ParseResult<ScheduleSpec>.Success(var spec)
            ? spec
            : null;

    [TestCaseSource(nameof(Intervals))]
    public void EveryCombination_Runs(string interval)
    {
        Check(CombinationsOf(interval).Select(clauses => Join(interval, clauses)));

        var faults = (from clauses in CombinationsOf(interval)
            let phrase = Join(interval, clauses)
            where Parse(phrase) is not null
            let asked = AskedPhrase.Read(interval, clauses)
            from dialect in Dialects
            from fault in CompareWithTheWords(phrase, asked, dialect)
            select fault).ToList();
        Assert.That(faults, Is.Empty, $"{faults.Count} faults");
    }

    private static string Join(string interval, string[] clauses) =>
        string.Join(' ', clauses.Prepend(interval).Where(part => part != ""));

    [Test]
    public void EveryRow_Runs() => Check(RowPhrases);

    private static void Check(IEnumerable<string> phrases)
    {
        // Many phrases become the same text, which has to run only once. Different schedules must not share a description.
        HashSet<(CronDialect Dialect, string Cron)> ran = [];
        Dictionary<(string Description, bool NamesMidnight), CronSchedule> described = [];
        var count = 0;
        foreach (var phrase in phrases)
        {
            if (Parse(phrase) is not { } spec)
            {
                continue;
            }

            foreach (var dialect in Dialects)
            {
                count++;
                var relaxed = ScheduleRelaxer.Relax(spec, dialect);
                var cron = Relaxing.Render(relaxed.Schedule, dialect, phrase);
                var context = $"'{phrase}' for {dialect.Name}: {cron}\n{string.Join('\n', relaxed.Warnings)}";

                CheckWarnings(spec, relaxed, dialect, context);
                Assert.That(Years(relaxed.Schedule), Is.EqualTo(CronSchedule.SampleYears), $"runs every year: {context}");
                if (relaxed.Warnings is [var warning, ..])
                {
                    var key = (warning.Message[warning.Message.IndexOf(" This runs ", StringComparison.Ordinal)..], spec.TimeOfDay is not null);
                    Assert.That(described.TryAdd(key, relaxed.Schedule) || described[key].HasSameFireTimes(relaxed.Schedule), Is.True, context);
                }

                if (ran.Add((dialect, cron)))
                {
                    CheckEngine(relaxed.Schedule, dialect, cron, context);
                }
            }
        }

        Assert.That(count, Is.Positive);
    }

    /// <summary>
    /// No warning for exactly what was asked, and at least one for everything else
    /// </summary>
    private static void CheckWarnings(ScheduleSpec spec, RelaxedSchedule relaxed, CronDialect dialect, string context)
    {
        // Strict mode asks for "every week on monday" instead of 7 days or 168 hours on Monday, which is the same
        var isNamedWeek = spec is { Unit: IntervalUnit.Days, Interval: 7 } or { Unit: IntervalUnit.Hours, Interval: 168 } &&
                          DayRuleReader.OfWeek(spec).Count > 0 && DayRuleReader.OfMonth(spec).Count == 0;
        var exact = CronScheduleCompiler.Compile(isNamedWeek ? spec with { Interval = 1, Unit = IntervalUnit.Weeks } : spec);
        var isExact = exact is ParseResult<CronSchedule>.Success(var asked) && asked.HasSameFireTimes(relaxed.Schedule);

        Assert.That(relaxed.Warnings, isExact ? Is.Empty : Is.Not.Empty, context);
        Assert.That(relaxed.Warnings, Is.Unique, context);
        foreach (var warning in relaxed.Warnings)
        {
            Assert.That(warning.Kind, Is.EqualTo(ParseWarningKind.Adjusted), context);
            Assert.That(warning.Message, Does.Contain(dialect.Name).And.Contain(" This runs ").And.EndWith("."), context);
        }

        // Whatever strict mode runs is changed only to run on dates, or in years, that it would skip
        if (exact is ParseResult<CronSchedule>.Success(var strict) && CronRenderer.FindUnsupportedPart(strict, dialect) is null &&
            SkippedDateDetector.Detect(strict, dialect) is null && Years(strict) == CronSchedule.SampleYears)
        {
            Assert.That(relaxed.Schedule, Is.EqualTo(strict), context);
        }
    }

    /// <summary>
    /// In how many of the sampled years it runs
    /// </summary>
    private static int Years(CronSchedule schedule) => schedule.SampleDates().Select(date => date.Year).Distinct().Count();

    /// <summary>
    /// How much more or less often it may run, and how much longer the longest gap may be. Cron's own step may run 1.5 times
    /// as often, and some of these steps are limited further by a weekday.
    /// </summary>
    private const double LargestRateRatio = 1.6;
    private const double LargestGapRatio = 2;

    /// <summary>
    /// Compares the real runs with the words of the phrase: how often, the longest gap, and every clause
    /// </summary>
    private static IEnumerable<string> CompareWithTheWords(string phrase, AskedPhrase asked, CronDialect dialect)
    {
        var relaxed = Relaxing.Relax(phrase, dialect);
        var messages = string.Join(' ', relaxed.Warnings.Select(warning => warning.Message));
        var cron = Relaxing.Render(relaxed.Schedule, dialect, phrase);
        var runs = RealRuns.Of(cron, dialect);
        var context = $"'{phrase}' for {dialect.Name}: {cron} | {messages}";
        foreach (var clause in asked.Clauses.Where(clause => !Holds(clause, asked, runs) && !IsNamed(clause, messages)))
        {
            yield return $"nothing says that \"{clause.Text}\" is lost: {context}";
        }

        foreach (var clause in asked.Clauses.Where(clause =>
                     clause.PromisedWeekdays is { } promised && !runs.Dates.All(date => promised.Contains(date.DayOfWeek)) &&
                     !messages.Contains(clause.PromiseName, StringComparison.Ordinal)))
        {
            yield return $"nothing says that the weekday of \"{clause.Text}\" is lost: {context}";
        }

        if (!KeepsInterval(asked, runs) && !messages.Contains(asked.Interval, StringComparison.Ordinal))
        {
            yield return $"nothing says that \"{asked.Interval}\" changed: {context}";
        }

        if (asked is { HasRange: true, Weekdays: not null } && CheckReading(asked, runs, messages) is { } untrue)
        {
            yield return $"{untrue}: {context}";
        }

        foreach (var fault in asked.HasRange && messages != "" ? CheckRange(asked, runs, cron) : [])
        {
            yield return $"{fault}: {context}";
        }

        var exceptions = RelaxedException.All.Where(exception => exception.Applies(asked, dialect)).ToList();
        foreach (var fault in CompareRate(asked, runs, dialect, exceptions))
        {
            yield return $"{fault}: {context}";
        }
    }

    /// <summary>
    /// Compares what a message says about a weekday in a range of days with the calendar
    /// </summary>
    private static string? CheckReading(AskedPhrase asked, RealRuns runs, string messages)
    {
        var months = runs.Dates.Select(date => date.Month).Distinct().ToList();
        var days = asked.CountDaysThatAreBoth(months, out var everyYear);
        var runsOnBoth = runs.Dates.All(date => asked.Clauses.All(clause =>
            (!clause.IsRange || clause.Date!(date)) && (clause.Weekdays?.Contains(date.DayOfWeek) ?? true)));
        bool Says(string words) => messages.Contains(words, StringComparison.Ordinal);

        bool?[] claims =
        [
            Says("runs on the days that are both") ? runsOnBoth : null,
            Says("but in some years no day") ? !everyYear && !runsOnBoth : null,
            Says("but all days that are both would be too often") ? everyYear && !runsOnBoth && days > runs.Dates.Count : null,
            Says("cannot combine them, so it uses dates only") ? !runsOnBoth : null
        ];
        return claims.OfType<bool>().ToList() switch
        {
            [true] => null,
            [false] => "what it says about the weekday and the range is not true",
            var other => $"says {other.Count} things about the weekday and the range"
        };
    }

    /// <summary>
    /// What holds for a range of days whatever the interval is: every named month that has the range runs, nothing runs
    /// outside of it, and no date is listed that never comes
    /// </summary>
    private static IEnumerable<string> CheckRange(AskedPhrase asked, RealRuns runs, string cron)
    {
        var skipped = asked.NamedMonthsInRange.Except(runs.Dates.Select(date => date.Month)).ToList();
        if (skipped.Count > 0)
        {
            yield return $"never runs in month {string.Join(" and ", skipped)}";
        }

        if (asked.HasRangeEveryYear && !runs.Dates.All(asked.IsInRange))
        {
            yield return "runs outside the range";
        }

        // The whole range can be written as it was asked, and then ends with a shorter month
        var fields = cron.Split(' ')[^3..];
        var listed = fields[0].Split(',').Where(part => part.All(char.IsAsciiDigit)).Select(int.Parse).ToList();
        var longest = runs.Dates.Select(date => date.Month).Distinct().Max(month => DateTime.DaysInMonth(2028, month));
        var isWholeRange = asked.Weekdays is null && (asked.Days <= 1 || asked.Unit is "month" or "year");
        if (!isWholeRange && listed.Any(date => date > longest))
        {
            yield return $"lists day {listed.Max()}, which never comes";
        }
    }

    private static IEnumerable<string> CompareRate(
        AskedPhrase asked, RealRuns runs, CronDialect dialect, IReadOnlyList<RelaxedException> exceptions)
    {
        var dates = asked.Dates();
        var expected = exceptions.Select(exception => exception.DatesPerYear).OfType<Func<AskedPhrase, CronDialect, double>>().FirstOrDefault();
        var datesPerYear = expected?.Invoke(asked, dialect) ?? (double)dates.Count / CronSchedule.SampleYears;
        var rateOfDates = (double)runs.Dates.Count / CronSchedule.SampleYears / datesPerYear;
        if (rateOfDates is > LargestRateRatio or < 1 / LargestRateRatio)
        {
            yield return $"runs on {rateOfDates:0.##} times as many dates";
        }

        var rateOfTimes = runs.Times.Count / asked.RunsPerDate();
        if (!exceptions.Any(exception => exception.ChangesTimes) && (rateOfTimes is > LargestRateRatio or < 1 / LargestRateRatio))
        {
            yield return $"runs {rateOfTimes:0.##} times as often on each date";
        }

        // Where a rule gives the number of dates, they are at most about its interval apart. Named months, and ranges that do
        // not have the weekday in every month, leave a gap of their own.
        var longestGap = expected is null ? AskedPhrase.LongestGap(dates) : asked.Months is null ? Math.Max(asked.Days, 31) : 366;
        if (asked is { RangeLength: > 0 and < 7, Weekdays: not null } || asked.Says("on 5th monday"))
        {
            longestGap = Math.Max(longestGap, asked.LongestGapOfClauses(onOneWeekday: expected is not null));
        }

        if (!exceptions.Any(exception => exception.LeavesGap) && AskedPhrase.LongestGap(runs.Dates) > longestGap * LargestGapRatio)
        {
            yield return $"longest gap {AskedPhrase.LongestGap(runs.Dates)} days instead of {longestGap:0}";
        }
    }

    private static bool Holds(AskedClause clause, AskedPhrase asked, RealRuns runs) =>
        (clause.Year is null) &&
        runs.Dates.All(date =>
            (clause.Date?.Invoke(date) ?? true) &&
            (clause.Weekdays?.Contains(date.DayOfWeek) ?? true) &&
            (clause.Months?.Contains(date.Month) ?? true)) &&
        runs.Times.All(time => (clause.Hours?.Contains(time.Hour) ?? true) && (clause.Minutes?.Contains(time.Minute) ?? true)) &&
        // Something that would also run at 5pm exactly says why it does not
        (clause.End is not { } end || (!runs.Times.Any(time => time.Hour == end.Hour && time > end) &&
                                       (runs.Times.Contains(end) || asked.Days * 24 >= 1 || asked.Minutes?.Contains(0) == false))) &&
        // "at 9am at minutes 0,30" is in the hour of 9am
        (clause.Time is not { } start || runs.Times.Contains(start) || (asked.Minutes is not null && runs.Times.Any(time => time.Hour == start.Hour)));

    private static bool IsNamed(AskedClause clause, string messages) =>
        clause.Names.Any(name => messages.Contains(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Whether it runs in every chosen minute, hour, day, week, month or year, or evenly every few of them
    /// </summary>
    private static bool KeepsInterval(AskedPhrase asked, RealRuns runs)
    {
        // 7 days or 168 hours on Monday are every Monday, which needs no change
        if (Math.Abs(asked.Days - 7) < 0.001 && asked.Weekdays is not null)
        {
            return true;
        }

        var size = asked.Unit switch { "second" or "minute" => 60, "hour" => 24, "month" => 12, _ => 1 };
        return asked.Count == 1 || size % asked.Count == 0 || asked.Count % size == 0 && size > 1 && asked.Days < 1.01 ||
               (asked.Unit is "minute" or "hour" && asked.Clauses.Any(clause => clause.Text.StartsWith("between", StringComparison.Ordinal) &&
                                                                              (asked.Unit == "hour" ? clause.Hours : clause.Minutes) is not null)) ||
               (asked.HasRange && asked.Days % 1 < 0.001 && runs.Dates.SequenceEqual(asked.Dates())); // 36 hours always change
    }

    /// <summary>
    /// An exception that nothing needs could hide a fault. Each one covers a phrase that fails without it.
    /// </summary>
    [Test]
    public void EveryException_IsNeeded()
    {
        ConcurrentDictionary<RelaxedException, string> needed = [];
        Parallel.ForEach(Intervals, interval => FindNeededExceptions(interval, needed));

        Assert.That(RelaxedException.All.Except(needed.Keys).Select(exception => exception.Reason), Is.Empty);
    }

    /// <summary>
    /// Adds the exceptions that are the only one for some phrase, and without which it fails. Stops when all are found.
    /// </summary>
    private static void FindNeededExceptions(string interval, ConcurrentDictionary<RelaxedException, string> needed)
    {
        foreach (var clauses in CombinationsOf(interval).TakeWhile(_ => needed.Count < RelaxedException.All.Count))
        {
            var phrase = Join(interval, clauses);
            if (Parse(phrase) is null)
            {
                continue;
            }

            var asked = AskedPhrase.Read(interval, clauses);
            foreach (var dialect in Dialects)
            {
                if (RelaxedException.All.Where(exception => exception.Applies(asked, dialect)).ToList() is [var only] && !needed.ContainsKey(only) &&
                    CompareRate(asked, RealRuns.Of(Relaxing.Cron(phrase, dialect), dialect), dialect, []).Any())
                {
                    needed.TryAdd(only, phrase);
                }
            }
        }
    }

    private static void CheckEngine(CronSchedule schedule, CronDialect dialect, string cron, string context)
    {
        ICronEngine engine = dialect == CronDialect.NCrontab ? new NCrontabEngine() : new HangfireEngine();
        var runs = engine.Next(cron, DateTimeZone.Utc, From.InUtc().ToInstant(), 12);
        Assert.That(runs, Is.EqualTo(ModelFireTimes.Next(schedule, From, 12)), context);

        // The first Friday of January can be up to 53 weeks after the last one. Dates that are more than a week apart can
        // have the weekday at their start in one year and at their end in the next: January 1, 2027 and January 31, 2028.
        var apart = 0;
        if (schedule.Day is WeekdaysOnDates { Dates: var dates } && schedule.Months.Values(1, 12) is { Count: < 12 } months)
        {
            var days = dates.Days.Values(1, 31);
            apart = Math.Max(0, (months[^1] - months[0]) * 31 + days[^1] - days[0] - 6);
        }

        Assert.That(runs[0], Is.LessThan(From.PlusWeeks(53).PlusDays(1 + apart)), context);
    }

    private static IEnumerable<TestCaseData> IntervalsUpTo1000() =>
        from unit in Enum.GetValues<IntervalUnit>()
        from dialect in Dialects
        where unit != IntervalUnit.Seconds || dialect != CronDialect.Unix
        select new TestCaseData(unit, dialect).SetArgDisplayNames($"{unit}", dialect.Name);

    /// <summary>
    /// The closest even interval, found by trying all of them. Written without the relaxer's code.
    /// </summary>
    [TestCaseSource(nameof(IntervalsUpTo1000))]
    public void IntervalIsTheClosest(object unitValue, object dialectValue)
    {
        var (unit, dialect) = ((IntervalUnit)unitValue, (CronDialect)dialectValue);
        for (var interval = 2; interval <= 1000; interval++)
        {
            var phrase = $"every {interval} {unit.ToString().ToLowerInvariant()}";
            var cron = ClosestCron(interval, unit);
            var hasSeconds = cron.Split(' ').Length == 6;
            Assert.That(Relaxing.Cron(phrase, dialect), Is.EqualTo(dialect == CronDialect.NCrontab && !hasSeconds ? $"0 {cron}" : cron), phrase);
        }
    }

    /// <summary>
    /// Seconds on Unix become the nearest whole number of minutes, and then run like those minutes
    /// </summary>
    [Test]
    public void SecondsOnUnix_AreTheNearestMinutes()
    {
        for (var seconds = 1; seconds <= 1000; seconds++)
        {
            var asked = seconds / 60d;
            var minutes = Enumerable.Range(1, 20).OrderBy(minute => Ratio(minute, asked)).ThenByDescending(minute => minute).First();
            Assert.That(
                Relaxing.Cron($"every {seconds} seconds", CronDialect.Unix),
                Is.EqualTo(Relaxing.Cron($"every {minutes} minutes", CronDialect.Unix)), $"{seconds} seconds");
        }
    }

    private const double DaysPerMonth = 365.2425 / 12;

    private static double Ratio(double first, double second) => Math.Max(first / second, second / first);

    private static string ClosestCron(int interval, IntervalUnit unit)
    {
        // 420 seconds are exactly 7 minutes
        var inLarger = unit switch
        {
            IntervalUnit.Seconds or IntervalUnit.Minutes => 60,
            IntervalUnit.Hours => 24,
            _ => int.MaxValue
        };
        if (interval % inLarger == 0)
        {
            return ClosestCron(interval / inLarger, unit + 1);
        }

        // Cron's own step, when it runs at most 1.5 times as often
        var each = interval == 1 ? "*" : $"*/{interval}";
        var step = unit switch
        {
            IntervalUnit.Seconds => new Candidate(60, $"{each} * * * * *"),
            IntervalUnit.Minutes => new Candidate(60, $"{each} * * * *"),
            IntervalUnit.Hours => new Candidate(24, $"0 {each} * * *"),
            IntervalUnit.Months => new Candidate(12, $"0 0 1 {each} *"),
            _ => null
        };
        if (step is not null && interval < step.Length && Math.Ceiling(step.Length / interval) * interval / step.Length <= 1.5)
        {
            return step.Cron;
        }

        var days = unit switch
        {
            IntervalUnit.Seconds => interval / 86400d,
            IntervalUnit.Minutes => interval / 1440d,
            IntervalUnit.Hours => interval / 24d,
            IntervalUnit.Days => interval,
            IntervalUnit.Weeks => interval * 7d,
            IntervalUnit.Months => interval * DaysPerMonth,
            _ => interval * DaysPerMonth * 12
        };

        return Candidates(days).OrderBy(candidate => Ratio(candidate.Length, days)).ThenByDescending(candidate => candidate.Length).First().Cron;
    }

    /// <param name="Length">The time between two runs in days, or the size of a field</param>
    /// <param name="Cron">5 fields, or 6 with seconds</param>
    private sealed record Candidate(double Length, string Cron);

    private static IEnumerable<Candidate> Candidates(double days)
    {
        foreach (var number in Enumerable.Range(1, 30))
        {
            var every = number == 1 ? "*" : $"*/{number}";
            if (60 % number == 0)
            {
                yield return new Candidate(number / 86400d, $"{every} * * * * *");
                yield return new Candidate(number / 1440d, $"{every} * * * *");
            }

            if (24 % number == 0 && number < 24)
            {
                yield return new Candidate(number / 24d, $"0 {every} * * *");
            }

            if (12 % number == 0 && number < 12)
            {
                yield return new Candidate(number * DaysPerMonth, $"0 0 1 {every} *");
            }

            // Days start again each month, and two or three weeks are two days of the month. The same limit holds for them.
            var runsPerDay = number is 14 or 21 ? 2 / DaysPerMonth : Math.Ceiling(31d / number) / 31;
            if (runsPerDay * days <= 1.5 || number is 1 or 7)
            {
                yield return new Candidate(number, number switch
                {
                    7 => "0 0 * * 0",
                    14 => "0 0 1,15 * *",
                    21 => "0 0 1,22 * *",
                    _ => $"0 0 {every} * *"
                });
            }
        }

        yield return new Candidate(DaysPerMonth * 12, "0 0 1 1 *");
    }
}
