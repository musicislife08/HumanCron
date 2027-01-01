using HumanCron.Cron;
using HumanCron.Cron.Days;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using HumanCron.Tests.Engines;
using HumanCron.Tests.Matrix;
using NodaTime;

namespace HumanCron.Tests.Cron;

/// <summary>
/// The promise of relaxed mode, for every phrase that the parser accepts there
/// </summary>
[TestFixture]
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

    private static ScheduleSpec? Parse(string phrase) =>
        new NaturalLanguageParser().Parse(phrase, new ScheduleParserOptions { TimeZone = DateTimeZone.Utc, Mode = TranslationMode.Relaxed })
            is ParseResult<ScheduleSpec>.Success(var spec)
            ? spec
            : null;

    [TestCaseSource(typeof(PhraseCombinations), nameof(PhraseCombinations.Intervals))]
    public void EveryCombination_Runs(string interval) => Check(PhraseCombinations.StartingWith(interval));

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
                CheckRate(spec, relaxed.Schedule, dialect, context);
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

    private static void CheckRate(ScheduleSpec spec, CronSchedule schedule, CronDialect dialect, string context)
    {
        Assert.That(Years(schedule), Is.EqualTo(CronSchedule.SampleYears), $"runs every year: {context}");

        var asked = RelaxedRate.Asked(spec, dialect);
        if (asked == 0)
        {
            return; // a date or a moment that never occurs
        }

        var ratio = RunRate.Of(schedule) / asked;
        Assert.That(ratio, Is.GreaterThanOrEqualTo(0.5), context);
        if (!CannotRunLessOften(spec, schedule))
        {
            Assert.That(ratio, Is.LessThanOrEqualTo(2), context);
        }
    }

    /// <summary>
    /// In how many of the sampled years it runs
    /// </summary>
    private static int Years(CronSchedule schedule) => schedule.SampleDates().Select(date => date.Year).Distinct().Count();

    /// <summary>
    /// The parts of the phrase that stay, or the yearly minimum, already need this many runs
    /// </summary>
    private static bool CannotRunLessOften(ScheduleSpec spec, CronSchedule schedule)
    {
        var months = spec.Month is MonthSpecifier.None ? 1 : schedule.Months.Values(1, 12).Count;
        var weekdays = DayRuleReader.OfWeek(spec) is [var named] ? named.Days.Count : 1;
        var daysPerYear = (double)schedule.SampleDates().Count() / CronSchedule.SampleYears;

        return daysPerYear <= months * weekdays ||
               // once in each minute or hour that the phrase names, and once in a window
               (spec.Unit == IntervalUnit.Seconds && spec.MinuteList is not null) ||
               (spec.Unit <= IntervalUnit.Minutes && spec.HourList is not null) ||
               (spec.HourStart is not null && schedule.Hours.Values(0, 23).Count == 1) ||
               // the design gives the 5th Monday the 28th of every month on Unix, and some years lack one in the chosen months
               (spec.NthOccurrence == 5 && schedule.Day is not NthWeekday { Nth: 5 });
    }

    private static void CheckEngine(CronSchedule schedule, CronDialect dialect, string cron, string context)
    {
        ICronEngine engine = dialect == CronDialect.NCrontab ? new NCrontabEngine() : new HangfireEngine();
        var runs = engine.Next(cron, DateTimeZone.Utc, From.InUtc().ToInstant(), 12);
        Assert.That(runs, Is.EqualTo(ModelFireTimes.Next(schedule, From, 12)), context);

        // The first Friday of January can be up to 53 weeks after the last one
        Assert.That(runs[0], Is.LessThan(From.PlusWeeks(53).PlusDays(1)), context);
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
