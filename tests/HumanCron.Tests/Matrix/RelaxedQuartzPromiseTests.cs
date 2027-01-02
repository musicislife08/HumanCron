using HumanCron.Models;
using HumanCron.Parsing;
using HumanCron.Tests.Converters;
using HumanCron.Tests.Cron;
using NodaTime;
using Quartz;
using Quartz.Extensibility;
using System.Collections.Concurrent;

namespace HumanCron.Tests.Matrix;

/// <summary>
/// The promise of relaxed mode for Quartz: every phrase that is understood succeeds, runs in Quartz, and says what differs.
/// The real runs are compared with the words of the phrase.
/// </summary>
[TestFixture]
[ByHand]
[Parallelizable(ParallelScope.Children)]
public class RelaxedQuartzPromiseTests
{
    private static readonly string[] Zones = ["UTC", "America/New_York", "Asia/Kolkata"];

    private const int DatesToCompare = 40;

    /// <summary>How much more or less often than asked an interval of days or longer may run</summary>
    private const double LargestRatio = 1.5;

    /// <summary>The dates of a trigger. Many phrases become the same one.</summary>
    private static readonly ConcurrentDictionary<string, Lazy<IReadOnlyList<DateOnly>>> Dates = [];

    [Test]
    public void EveryRow_KeepsThePromise()
    {
        var faults = (from phrase in RelaxedPromiseTests.RowPhrases
            where !IsNotUnderstood(phrase)
            from zone in Zones
            from fault in CompareWithStrict(phrase, zone)
            select fault).ToList();

        Assert.That(faults, Is.Empty, $"{faults.Count} faults");
    }

    [TestCaseSource(typeof(PhraseCombinations), nameof(PhraseCombinations.Intervals))]
    public void EveryCombination_KeepsThePromise(string interval)
    {
        var faults = new ConcurrentQueue<string>();
        var count = 0;
        var pairs = from first in PhraseCombinations.Clauses from second in PhraseCombinations.Clauses select new[] { first, second };
        Parallel.ForEach(pairs, clauses =>
        {
            var phrase = string.Join(' ', clauses.Prepend(interval).Where(part => part != ""));
            if (IsNotUnderstood(phrase))
            {
                return;
            }

            Interlocked.Increment(ref count);
            foreach (var fault in CompareWithStrict(phrase, "UTC").Concat(CompareWithTheWords(phrase, AskedPhrase.Read(interval, clauses))))
            {
                faults.Enqueue(fault);
            }
        });

        Assert.That(faults, Is.Empty, $"{faults.Count} faults");
        Assert.That(count, Is.GreaterThan(150), "too few phrases are understood");
    }

    private static bool IsNotUnderstood(string phrase) =>
        QuartzConverting.Convert(phrase, mode: TranslationMode.Relaxed) is ParseResult<IScheduleBuilder>.Error { Reason: ParseErrorReason.NotUnderstood };

    private static IEnumerable<string> CompareWithStrict(string phrase, string zone)
    {
        var result = QuartzConverting.Convert(phrase, zone, TranslationMode.Relaxed);
        if (result is not ParseResult<IScheduleBuilder>.Success relaxed)
        {
            yield return $"'{phrase}' in {zone}: {result}";
            yield break;
        }

        var context = $"'{phrase}' in {zone}: {Text(relaxed.Value)}\n{string.Join('\n', relaxed.Warnings)}";
        var trigger = QuartzConverting.AcceptTrigger(phrase, zone, mode: TranslationMode.Relaxed);
        if (QuartzConverting.ComputeFirstRun(trigger) is not { } first || first > QuartzConverting.Now.ToDateTimeOffset().AddYears(5))
        {
            yield return $"does not run within 5 years: {context}";
        }

        var order = new[] { ParseWarningKind.Adjusted, ParseWarningKind.SkipsDates, ParseWarningKind.StartTimeRequired };
        var kinds = relaxed.Warnings.Select(warning => Array.IndexOf(order, warning.Kind)).ToList();
        if (kinds.Contains(-1) || !kinds.SequenceEqual(kinds.Order()) || relaxed.Warnings.Distinct().Count() != relaxed.Warnings.Count)
        {
            yield return $"the warnings are repeated or have another order: {context}";
        }

        var isAdjusted = kinds.Contains(0);
        var strict = QuartzConverting.Convert(phrase, zone) as ParseResult<IScheduleBuilder>.Success;
        if (strict is not null && Text(strict.Value) == Text(relaxed.Value) ? !strict.Warnings.SequenceEqual(relaxed.Warnings) : !isAdjusted)
        {
            yield return $"nothing says what changed, or strict mode warns about something else: {context}";
        }
    }

    /// <summary>
    /// Every clause holds on the real dates, or a warning names it, and an interval of days or longer runs about as often
    /// </summary>
    private static IEnumerable<string> CompareWithTheWords(string phrase, AskedPhrase asked)
    {
        var trigger = QuartzConverting.AcceptTrigger(phrase, mode: TranslationMode.Relaxed);
        var warnings = ((ParseResult<TriggerBuilder<IJob>>.Success)QuartzConverting.ConvertToTrigger(phrase, mode: TranslationMode.Relaxed)).Warnings;
        var messages = string.Join(' ', warnings.Select(warning => warning.Message));
        var dates = Dates.GetOrAdd($"{Text(trigger)} from {trigger.StartTimeUtc}", _ => new Lazy<IReadOnlyList<DateOnly>>(() => RunDates(trigger))).Value;
        var context = $"'{phrase}': {Text(trigger)} on {string.Join(", ", dates.Take(5))} {messages}";

        foreach (var clause in asked.Clauses.Where(clause => !clause.IsNamedIn(messages) && !dates.All(date =>
                     (clause.Date?.Invoke(date) ?? true) && (clause.Weekdays?.Contains(date.DayOfWeek) ?? true) &&
                     (clause.Months?.Contains(date.Month) ?? true) && (clause.Year is null || clause.Year == date.Year))))
        {
            yield return $"nothing says that \"{clause.Text}\" is lost: {context}";
        }

        // Without a clause that leaves days out, the dates are as far apart as the interval says. Hours with a weekday follow
        // cron's steps, which RelaxedSweepTests checks.
        if (asked.Days >= 1 && !(asked.Unit == "hour" && asked.Weekdays is not null) && dates.Count > 2 && asked.Clauses.All(clause => clause is { Date: null, Months: null, Year: null, Weekdays: null or [_] }))
        {
            var apart = (dates[^1].DayNumber - dates[0].DayNumber) / (dates.Count - 1d);
            var expected = Math.Min(asked.Weekdays is null ? asked.Days : Math.Max(7, asked.Days), 100 * 365.25); // Quartz plans 100 years ahead
            if (apart / expected is > LargestRatio or < 1 / LargestRatio)
            {
                yield return $"runs every {apart:0.#} days instead of {expected:0.#}: {context}";
            }
        }
    }

    private static IReadOnlyList<DateOnly> RunDates(IOperableTrigger trigger)
    {
        List<DateOnly> dates = [];
        for (var next = QuartzConverting.ComputeFirstRun(trigger); next is { } run && dates.Count < DatesToCompare;
             next = trigger.GetFireTimeAfter(new DateTimeOffset(run.UtcDateTime.Date.AddDays(1).AddTicks(-1), TimeSpan.Zero)))
        {
            dates.Add(DateOnly.FromDateTime(run.UtcDateTime));
        }

        return dates;
    }

    private static string Text(IScheduleBuilder schedule) => Text(schedule.Build());

    private static string Text(ITrigger trigger) => trigger switch
    {
        ICronTrigger cron => cron.CronExpressionString!,
        IRecurrenceTrigger rule => rule.RecurrenceRule!,
        ICalendarIntervalTrigger interval => $"{interval.RepeatInterval} {interval.RepeatIntervalUnit}",
        _ => throw new InvalidOperationException($"Unknown trigger: {trigger.GetType().Name}")
    };
}
