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
