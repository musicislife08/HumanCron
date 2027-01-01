using HumanCron.Cron;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using HumanCron.Tests.Converters;
using HumanCron.Tests.Cron;
using HumanCron.Tests.Engines;
using NodaTime;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using LocalTimePattern = NodaTime.Text.LocalTimePattern;

namespace HumanCron.Tests.Matrix;

/// <summary>
/// The promise of relaxed mode, through the public converters that write cron: every phrase that is understood succeeds, runs in
/// the real engine, and says what differs. With and without a move between time zones.
/// </summary>
[TestFixture]
[Parallelizable(ParallelScope.Children)]
public partial class RelaxedPromiseTests
{
    private static readonly string[][] ZonePairs =
    [
        ["UTC", "UTC"], ["America/Phoenix", "UTC"], ["America/New_York", "UTC"], ["Asia/Kolkata", "UTC"],
        ["America/Chicago", "America/Phoenix"], ["Pacific/Auckland", "UTC"]
    ];

    private static readonly Instant Now = UnixConverting.Now;

    /// <summary>Many phrases become the same text, and each has to run only once</summary>
    private static readonly ConcurrentDictionary<(string Cron, bool IsNCrontab, int Count, LocalDateTime After), IReadOnlyList<LocalDateTime>> Ran = [];

    /// <summary>Every row of <see cref="PhraseRows"/>, also those that strict mode refuses</summary>
    public static readonly string[] RowPhrases =
    [
        .. new[]
        {
            PhraseRows.Documented, PhraseRows.QuartzAndHangfireOnly, PhraseRows.QuartzOnly, PhraseRows.Seconds, PhraseRows.ExactOrRefused,
            PhraseRows.PhoenixUserOnUtcServer, PhraseRows.NotUnderstood, PhraseRows.NotSupportedByTarget, PhraseRows.CalendarIntervals
        }.SelectMany(rows => rows).Select(row => row[0]).Distinct()
    ];

    [Test]
    public void EveryRow_KeepsThePromise() => Check(RowPhrases, _ => true, 100);

    [TestCaseSource(typeof(PhraseCombinations), nameof(PhraseCombinations.Intervals))]
    public void EveryCombination_KeepsThePromise(string interval)
    {
        // The order of two clauses makes no difference, which one zone is enough to show
        var inOneOrder = PhraseCombinations.StartingWith(interval)
            .Where((_, index) => index / PhraseCombinations.Clauses.Length <= index % PhraseCombinations.Clauses.Length).ToHashSet();
        Check(PhraseCombinations.StartingWith(interval), inOneOrder.Contains, 150);
    }

    /// <param name="phrases">The phrases, of which some are not understood</param>
    /// <param name="moves">Whether to convert a phrase between all zones</param>
    /// <param name="least">The number that must be understood</param>
    private static void Check(IEnumerable<string> phrases, Func<string, bool> moves, int least)
    {
        var faults = new ConcurrentQueue<string>();
        var count = 0;
        Parallel.ForEach(phrases, phrase =>
        {
            if (!IsUnderstood(phrase))
            {
                return;
            }

            Interlocked.Increment(ref count);
            foreach (var target in new[] { "Unix", "NCrontab", "Hangfire" })
            {
                foreach (var fault in CheckTarget(target, phrase, moves(phrase) ? ZonePairs : ZonePairs[..1]))
                {
                    faults.Enqueue(fault);
                }
            }
        });

        Assert.That(faults, Is.Empty, $"{faults.Count} faults");
        Assert.That(count, Is.GreaterThan(least), "too few phrases are understood");
    }

    private static bool IsUnderstood(string phrase) =>
        new NaturalLanguageParser().Parse(phrase, new ScheduleParserOptions { TimeZone = DateTimeZone.Utc, Mode = TranslationMode.Relaxed })
            is ParseResult<ScheduleSpec>.Success;

    private static IEnumerable<string> CheckTarget(string target, string phrase, string[][] zonePairs)
    {
        IReadOnlyList<LocalDate>? daysInOneZone = null;
        string? inOneZone = null;
        var strictInOneZone = (Convert(target, phrase, "UTC", "UTC", TranslationMode.Strict) as ParseResult<string>.Success)?.Value;

        // Hangfire stores the zone, so nothing moves
        foreach (var pair in target == "Hangfire" ? zonePairs[..1] : zonePairs)
        {
            var (user, server) = (pair[0], pair[1]);
            var context = $"'{phrase}' for {target} from {user} to {server}";
            var result = Convert(target, phrase, user, server, TranslationMode.Relaxed);
            if (result is not ParseResult<string>.Success relaxed)
            {
                yield return $"{context}: {result}";
                continue;
            }

            context = $"{context}: {relaxed.Value}\n{string.Join('\n', relaxed.Warnings)}";
            if (Run(target, relaxed.Value, 1, Now.InUtc().LocalDateTime) is not [var first] || first > Now.InUtc().LocalDateTime.PlusYears(5))
            {
                yield return $"does not run within 5 years: {context}";
                continue;
            }

            foreach (var fault in CheckWarnings(relaxed).Concat(CompareWithStrict(target, phrase, user, server, relaxed)))
            {
                yield return $"{fault}: {context}";
            }

            var move = Move(user, server);
            inOneZone ??= relaxed.Value;
            foreach (var fault in CheckMove(target, inOneZone, relaxed.Value, move))
            {
                yield return $"{fault}: {context}";
            }

            if (strictInOneZone is not null)
            {
                var strict = (Convert(target, phrase, user, server, TranslationMode.Strict) as ParseResult<string>.Success)?.Value;
                foreach (var fault in CheckMove(target, strictInOneZone, strict, move))
                {
                    yield return $"strict mode, {strict ?? "refused"}, {fault}: {context}";
                }
            }

            var days = Days(target, relaxed.Value, move);
            daysInOneZone ??= days;
            if (!days.SequenceEqual(daysInOneZone))
            {
                yield return $"runs on {string.Join(", ", days)} instead of {string.Join(", ", daysInOneZone)}: {context}";
            }

            foreach (var time in NamedTimes(relaxed).Where(time => NextTime(target, relaxed.Value, time + move) - move != time))
            {
                yield return $"never runs at {time}: {context}";
            }
        }
    }

    /// <summary>
    /// Looks for a cron that runs at exactly the moved times. Where there is one, the result must run like it. Uses the runs
    /// of the engines and no code of the library.
    /// </summary>
    /// <param name="target">The scheduler</param>
    /// <param name="original">The cron without a move</param>
    /// <param name="moved">The cron after the move, or null when it is refused</param>
    /// <param name="move">The time from the user's zone to the server's</param>
    private static IEnumerable<string> CheckMove(string target, string original, string? moved, Period move)
    {
        if (move.Equals(Period.Zero))
        {
            yield break;
        }

        if (ExactMoves.GetOrAdd((original, target == "NCrontab", move), static key => FindExactMove(key.Cron, key.IsNCrontab, key.Move)) is not { } exact)
        {
            if (moved is not null && RunsOfMinutes(moved, target == "NCrontab") is var inexact &&
                ShiftRuns(RunsOfMinutes(original, target == "NCrontab"), move) is { } expected && IsSame(inexact, expected))
            {
                yield return "the search for an exact cron misses this one";
            }
        }
        else if (moved is null || !IsSame(RunsOfMinutes(moved, target == "NCrontab"), RunsOfMinutes(exact, target == "NCrontab")))
        {
            yield return $"{exact} is exact";
        }
    }

    private static readonly ConcurrentDictionary<(string Cron, bool IsNCrontab, Period Move), string?> ExactMoves = [];

    private static string? FindExactMove(string cron, bool isNCrontab, Period move)
    {
        if (ShiftRuns(RunsOfMinutes(cron, isNCrontab), move) is not { } expected)
        {
            return null;
        }

        var hours = Join(expected.Times.Select(time => time.Hour));
        var minutes = Join(expected.Times.Select(time => time.Minute));
        var dates = Join(expected.Dates.Select(date => date.Day));
        var months = Join(expected.Dates.Select(date => date.Month));
        var weekdays = Join(expected.Dates.Select(date => (int)date.DayOfWeek));

        // Every cron has some months, dates and weekdays. If one runs on these days, then so does the one that lists what occurs.
        string[] days = [$"{dates} {months} *", $"* {months} {weekdays}", .. isNCrontab ? [$"{dates} {months} {weekdays}"] : Array.Empty<string>()];
        return days.Select(day => $"{(isNCrontab ? "0 " : "")}{minutes} {hours} {day}")
            .FirstOrDefault(candidate => IsSame(RunsOfMinutes(candidate, isNCrontab), expected));

        static string Join(IEnumerable<int> values) => string.Join(',', values.Distinct().Order());
    }

    /// <summary>
    /// The same runs on the server, or null when they are not the same times on all of the days
    /// </summary>
    private static RealRuns? ShiftRuns(RealRuns runs, Period move)
    {
        var length = TimeSpan.FromTicks(move.ToDuration().BclCompatibleTicks);
        var moved = runs.Times.Select(time => (Time: time.Add(length, out var days), Days: days)).ToList();
        var everyDay = runs.Dates.Count == AskedPhrase.Last.DayNumber - AskedPhrase.First.DayNumber + 1;
        return everyDay || moved.Select(time => time.Days).Distinct().Count() == 1
            ? new RealRuns([.. everyDay ? runs.Dates : runs.Dates.Select(date => date.AddDays(moved[0].Days))], [.. moved.Select(time => time.Time).Order()])
            : null;
    }

    /// <summary>
    /// The first and last day of the sampled years can be on either side of them
    /// </summary>
    private static bool IsSame(RealRuns first, RealRuns second) =>
        first.Times.SequenceEqual(second.Times) && Inside(first).SequenceEqual(Inside(second));

    private static IEnumerable<DateOnly> Inside(RealRuns runs) => runs.Dates.Where(date => date > AskedPhrase.First.AddDays(1) && date < AskedPhrase.Last.AddDays(-1));

    /// <summary>
    /// The runs of 28 years without the seconds, which no move changes
    /// </summary>
    private static RealRuns RunsOfMinutes(string cron, bool isNCrontab) => cron.Split(' ') is { Length: 6 } fields
        ? RealRuns.Of($"0 {string.Join(' ', fields[1..])}", isNCrontab ? CronDialect.NCrontab : CronDialect.Hangfire)
        : RealRuns.Of(cron, CronDialect.Unix);

    private static IEnumerable<string> CheckWarnings(ParseResult<string>.Success relaxed)
    {
        var order = new[] { ParseWarningKind.Adjusted, ParseWarningKind.SkipsDates, ParseWarningKind.ClockChange };
        var kinds = relaxed.Warnings.Select(warning => Array.IndexOf(order, warning.Kind)).ToList();
        if (kinds.Contains(-1) || !kinds.SequenceEqual(kinds.Order()))
        {
            yield return "the warnings have another order";
        }

        if (relaxed.Warnings.Distinct().Count() != relaxed.Warnings.Count)
        {
            yield return "a warning is repeated";
        }

        if (relaxed.Warnings.Where(warning => warning.Kind == ParseWarningKind.Adjusted).Select(warning => warning.Message[warning.Message.IndexOf(" This runs ", StringComparison.Ordinal)..]).Distinct().Count() > 1)
        {
            yield return "the warnings name different runs";
        }
    }

    /// <summary>
    /// The same warnings as in strict mode for the same runs. Otherwise one that something changed, unless strict mode refuses
    /// something that the target can run exactly in other words: every 7 days on Monday.
    /// </summary>
    private static IEnumerable<string> CompareWithStrict(string target, string phrase, string user, string server, ParseResult<string>.Success relaxed)
    {
        var isAdjusted = relaxed.Warnings.Any(warning => warning.Kind == ParseWarningKind.Adjusted);
        if (Convert(target, phrase, user, server, TranslationMode.Strict) is ParseResult<string>.Success strict)
        {
            if (strict.Value == relaxed.Value ? !strict.Warnings.SequenceEqual(relaxed.Warnings) : !isAdjusted)
            {
                yield return $"strict mode has {strict.Value} {string.Join(' ', strict.Warnings)}";
            }

            yield break;
        }

        if (isAdjusted == IsExactlyWhatThePhraseSays(target, phrase, user, server, relaxed.Value))
        {
            yield return isAdjusted ? "warns about an exact result" : "strict mode refuses this, and nothing says what changed";
        }
    }

    private static bool IsExactlyWhatThePhraseSays(string target, string phrase, string user, string server, string cron)
    {
        // Strict mode wants "every week on monday", which is the same
        var words = Regex.Replace(phrase, "^every (168 hours|7 days)(?=.* on (mon|week))", "every week");
        var options = new ScheduleParserOptions { TimeZone = DateTimeZone.Utc, Mode = TranslationMode.Relaxed };
        if (new NaturalLanguageParser().Parse(words, options) is not ParseResult<ScheduleSpec>.Success(var spec) ||
            CronScheduleCompiler.Compile(spec) is not ParseResult<CronSchedule>.Success(var exact) || exact.Year is not null)
        {
            return false;
        }

        var move = Move(user, server);
        TimeOnly[] times =
        [
            .. from hour in exact.Hours.Values(0, 23)
            from minute in exact.Minutes.Values(0, 59)
            from second in exact.Seconds.Values(0, 59)
            select new TimeOnly(hour, minute, second)
        ];
        var oneTime = exact with { Hours = new ValueList([times[0].Hour]), Minutes = new ValueList([times[0].Minute]), Seconds = new ValueList([times[0].Second]) };
        var days = ModelFireTimes.Next(oneTime, FirstDay.AtMidnight().PlusSeconds(-1), 20).Select(run => run.Date);

        // The next two runs after every half hour show a difference in hours, minutes or seconds
        return Days(target, cron, move).SequenceEqual(days) &&
               Enumerable.Range(0, 48).Select(half => new LocalTime(half / 2, half % 2 * 30)).All(moment =>
                   NextTime(target, cron, moment + move) - move is var first && first == NextExact(moment) &&
                   NextTime(target, cron, first.PlusSeconds(1) + move) - move == NextExact(first.PlusSeconds(1)));

        LocalTime NextExact(LocalTime from) =>
            LocalTime.FromTimeOnly(times.Where(time => time >= from.ToTimeOnly()).DefaultIfEmpty(times[0]).First());
    }

    /// <summary>
    /// The times of day that the warnings name as the new ones
    /// </summary>
    private static IEnumerable<LocalTime> NamedTimes(ParseResult<string>.Success relaxed) =>
        from warning in relaxed.Warnings
        from Match match in (warning.Kind == ParseWarningKind.ClockChange ? TimeBeforeClockChange() : NewTime()).Matches(warning.Message)
        let text = match.Groups["time"].Value.ToUpperInvariant()
        let pattern = text.Count(character => character == ':') switch { 0 => "htt", 1 => "h:mmtt", _ => "h:mm:sstt" }
        select LocalTimePattern.CreateWithInvariantCulture(pattern).Parse(text).Value;

    [GeneratedRegex(@"moves? to (?:the hour that starts at )?(?<time>[0-9:]+[ap]m)|for example at (?<time>[0-9:]+[ap]m)")]
    private static partial Regex NewTime();

    [GeneratedRegex(@"instead of (?<time>[0-9:]+[ap]m)")]
    private static partial Regex TimeBeforeClockChange();

    private static readonly LocalDate FirstDay = new(2027, 1, 12);

    /// <summary>
    /// The first dates for the user. One of the times of day is enough, because all runs of a day stay on it.
    /// </summary>
    private static List<LocalDate> Days(string target, string cron, Period move)
    {
        var fields = cron.Split(' ');
        var time = NextTime(target, cron, LocalTime.Midnight);
        var once = fields.Length == 6 ? $"{time.Second} {time.Minute} {time.Hour}" : $"{time.Minute} {time.Hour}";
        return Run(target, $"{once} {string.Join(' ', fields[^3..])}", 25, FirstDay.PlusDays(-2).AtMidnight())
            .Select(run => (run - move).Date).SkipWhile(date => date < FirstDay).Take(20).ToList();
    }

    /// <summary>
    /// The first time of day on the server from a moment on, also when that is on the next day
    /// </summary>
    private static LocalTime NextTime(string target, string cron, LocalTime from)
    {
        var fields = cron.Split(' ');
        return Run(target, $"{string.Join(' ', fields[..^3])} * * *", 1, (FirstDay + from).PlusSeconds(-1))[0].TimeOfDay;
    }

    private static Period Move(string user, string server) => Period.FromSeconds(ZoneDifference.InSeconds(
        DateTimeZoneProviders.Tzdb[user], DateTimeZoneProviders.Tzdb[server], Now));

    /// <summary>
    /// The first runs in the engine of the target. Unix text runs in Hangfire's, which reads it the same way.
    /// </summary>
    private static IReadOnlyList<LocalDateTime> Run(string target, string cron, int count, LocalDateTime after) =>
        Ran.GetOrAdd((cron, target == "NCrontab", count, after), static key =>
            (key.IsNCrontab ? new NCrontabEngine() : (ICronEngine)new HangfireEngine()).Next(key.Cron, DateTimeZone.Utc, key.After.InUtc().ToInstant(), key.Count));

    private static ParseResult<string> Convert(string target, string phrase, string user, string server, TranslationMode mode) => target switch
    {
        "Unix" => UnixConverting.Convert(phrase, user, server, mode),
        "NCrontab" => NCrontabConverting.Convert(phrase, user, server, mode),
        _ => HangfireConverting.Convert(phrase, user, mode)
    };
}
