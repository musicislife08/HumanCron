using HumanCron.Cron;
using HumanCron.Models;
using HumanCron.Parsing;
using HumanCron.Tests.Cron;
using HumanCron.Utilities;

namespace HumanCron.Tests.Matrix;

/// <summary>
/// "every 2 days between the 20th and 10th" counts from June 20 to June 30, and on to July 2. From July 20 it counts on to August 1. No scheduler can say
/// that, because its dates are the same in every month.
/// </summary>
[TestFixture]
public class WrappedStepTests
{
    [TestCase("every 2 days between the 20th and 10th",
        "Between the 20th and 10th, every 2 days counts on past the end of the month. The days after that depend on how long the month is, but {0} uses the same " +
        "dates in every month. If you want that, use \"every month on the 1st, 3rd, 5th, 7th, 9th, 20th, 22nd, 24th, 26th, 28th, 30th\".")]
    [TestCase("every 3 days between the 25th and 5th at 9am",
        "Between the 25th and 5th, every 3 days counts on past the end of the month. The days after that depend on how long the month is, but {0} uses the same " +
        "dates in every month. If you want that, use \"every month on the 3rd, 25th, 28th, 31st at 9am\".")]
    [TestCase("every 48 hours between the 30th and 2nd",
        "Between the 30th and 2nd, every 2 days counts on past the end of the month. The days after that depend on how long the month is, but {0} uses the same " +
        "dates in every month. If you want that, use \"every month on the 1st and 30th\".")]
    // With chosen months, those after the end of the last one are missing too
    [TestCase("every 5 days between the 16th and 3rd in november",
        "Between the 16th and 3rd, every 5 days counts on past the end of the month, but {0} only runs in the months that the phrase chooses, and always on the same dates. " +
        "It would run every year on the 16th, 21st and 26th of November at 12am. If that is fine, use \"every month on the 16th, 21st, 26th in november\".")]
    [TestCase("every 2 days between the 20th and 10th in january,february",
        "Between the 20th and 10th, every 2 days counts on past the end of the month, but {0} only runs in the months that the phrase chooses, and always on the same dates. " +
        "It would run every year on the 1st, 3rd, 5th, 7th, 9th, 20th, 22nd, 24th, 26th, 28th and 30th of January and February at 12am, where these dates exist. " +
        "If that is fine, use \"every month on the 1st, 3rd, 5th, 7th, 9th, 20th, 22nd, 24th, 26th, 28th, 30th in january,february\".")]
    public void Strict_Refuses(string phrase, string message)
    {
        foreach (var scheduler in EveryScheduler.Names)
        {
            Assert.That(EveryScheduler.Refuse(phrase, scheduler), Is.EqualTo(string.Format(message, scheduler)));
        }
    }

    /// <summary>
    /// The schedules that 31 days a month would give look complete, so the step has to be checked before the runs after the month end
    /// </summary>
    [TestCase("every 5 days between the 16th and 3rd in november")]
    [TestCase("every 5 days between the 16th and 3rd")]
    [TestCase("every 10 days between the 31st and 5th")]
    public void Strict_RefusesWhenOnlyAShorterMonthHasRunsAfterItsEnd(string phrase)
    {
        foreach (var scheduler in EveryScheduler.Names)
        {
            EveryScheduler.Refuse(phrase, scheduler);
        }
    }

    [TestCase("every 2 days between the 20th and 10th", "0 0 1,3,5,7,9,20,22,24,26,28,30 * *",
        "Between the 20th and 10th, every 2 days counts on past the end of the month. The days after that depend on how long the month is, but {0} uses the same dates " +
        "in every month. This runs on the 1st, 3rd, 5th, 7th, 9th, 20th, 22nd, 24th, 26th, 28th and 30th of every month, where these dates exist.")]
    [TestCase("every 48 hours between the 30th and 2nd", "0 0 1,30 * *",
        "Between the 30th and 2nd, every 48 hours counts on past the end of the month. The days after that depend on how long the month is, but {0} uses the same dates " +
        "in every month. This runs on the 1st and 30th of every month, where these dates exist.")]
    public void Relaxed_KeepsTheDatesAndSaysSo(string phrase, string cron, string warning)
    {
        foreach (var scheduler in EveryScheduler.Names)
        {
            var result = EveryScheduler.Accept(phrase, scheduler, TranslationMode.Relaxed);

            Assert.That(result.Value, Is.EqualTo(scheduler switch { "NCrontab" => $"0 {cron}", "Quartz" => $"0 {cron[..^1]}?", _ => cron }));
            Assert.That(result.Warnings, Is.EqualTo(new[] { new ParseWarning(ParseWarningKind.Adjusted, string.Format(warning, scheduler)) }));
        }
    }

    // A step of 1 has every day, and nothing of the others runs after the end of any of their months
    [TestCase("every day between the 20th and 10th", "0 0 1-10,20-31 * *")]
    [TestCase("every 20 days between the 20th and 5th", "0 0 20 * *")]
    [TestCase("every 5 days between the 16th and 3rd in january", "0 0 16,21,26,31 1 *")]
    public void Strict_AcceptsWhatIsTheSameAfterEveryMonth(string phrase, string cron)
    {
        foreach (var mode in Enum.GetValues<TranslationMode>())
        {
            Assert.That(EveryScheduler.Accept(phrase, "Unix cron", mode).Value, Is.EqualTo(cron));
            Assert.That(EveryScheduler.Accept(phrase, "Unix cron", mode).Warnings, Is.Empty);
            EveryScheduler.Accept(phrase, "Quartz", mode);
        }
    }

    /// <summary>
    /// Every accepted step runs in the engine on the days that are counted out from the real start of each range. Without a choice of months, every refused
    /// one would not.
    /// </summary>
    [Test]
    [ByHand]
    public void EveryStep_RunsOnTheCountedDaysOrIsRefused()
    {
        var ranges = from start in new[] { 2, 11, 16, 20, 25, 28, 29, 30, 31 } from end in new[] { 1, 2, 3, 5, 10, 15 } where start > end select (Start: start, End: end);
        var cases = from range in ranges
            from step in new[] { 1, 2, 3, 5, 7, 10, 14, 16, 20, 30 }
            from months in new[] { "", "in january", "in february", "in april", "in january,february", "between june and august" }
            select (range.Start, range.End, Step: step, Months: months);
        var (accepted, refused) = (0, 0);

        var faults = cases.AsParallel().SelectMany(one =>
        {
            var words = $"between the {PhraseText.Ordinal(one.Start)} and {PhraseText.Ordinal(one.End)}";
            var asked = new AskedPhrase(one.Step, "day", [AskedClause.Range(words, one.Start, one.End), .. one.Months == "" ? [] : new[] { AskedClause.All[one.Months] }]);
            var phrase = $"{asked.Interval} {words} {one.Months}".Trim();
            var strict = EveryScheduler.Convert(phrase, "Hangfire") as ParseResult<string>.Success;
            var cron = strict?.Value ?? EveryScheduler.Accept(phrase, "Hangfire", TranslationMode.Relaxed).Value;
            var isExact = RealRuns.Of(cron, CronDialect.Hangfire).Dates.SequenceEqual(asked.Dates());
            Interlocked.Increment(ref strict is null ? ref refused : ref accepted);

            // What goes past the end of chosen months is refused for another reason, which WrappedWindowTests checks
            return strict is not null && !isExact ? [$"accepted: '{phrase}': {cron}"]
                : strict is null && isExact && one.Months == "" ? [$"refused: '{phrase}': {cron}"]
                : Array.Empty<string>();
        }).ToList();

        Assert.That(faults, Is.Empty, $"{faults.Count} faults");
        Assert.That(accepted, Is.GreaterThan(500));
        Assert.That(refused, Is.GreaterThan(1000));
    }
}
