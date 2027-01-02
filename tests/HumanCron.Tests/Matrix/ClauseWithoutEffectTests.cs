using HumanCron.Cron;
using HumanCron.Models;
using HumanCron.Parsing;
using HumanCron.Tests.Converters;
using NodaTime;
using Quartz;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace HumanCron.Tests.Matrix;

/// <summary>
/// An accepted phrase must not have words that change nothing. Each clause is taken away, and the runs must differ, unless the clause only says what would
/// happen anyway.
/// </summary>
[TestFixture]
public class ClauseWithoutEffectTests
{
    private static readonly string[] Clauses =
    [
        .. PhraseCombinations.Clauses.Where(clause => clause != ""), "at midnight", "at minutes 0", "on sunday", "on the 1st", "on weekends", "on monday-sunday",
        "between the 1st and 31st", "between hours 0 and 23", "between minutes 0 and 59", "between 0 and 59 of each hour", "between january and december"
    ];

    /// <summary>
    /// What a phrase may say although it is so anyway: the clause, and the intervals with which it is true
    /// </summary>
    private static readonly (string Clause, string Intervals)[] OnlySaysSo =
    [
        // The count starts there, which is also where it would start without the time
        ("^at (9am|9:10am|3:50pm|midnight)$", "^every (45|420) seconds$|^every [0-9]+ (minutes|hours)$"),
        // What cron fills in
        ("^(at midnight|at minutes 0)$", "^every ([0-9]+ )?(hour|day|week|month|year|monday)s?$|^every [0-9]+ minutes$"),
        ("^on sunday$", "^every week$"),
        ("^on the 1st$", "^every ([0-9]+ )?(month|year)s?$"),
        ("^(in january|on january 1st)$", "^every ([0-9]+ )?(month|year)s?$"),
        // All there are
        ("^(on monday-sunday|between the 1st and 31st|between hours 0 and 23|between minutes 0 and 59|between 0 and 59 of each hour|between january and december)$", "")
    ];

    [Test]
    [ByHand]
    public void EveryClause_ChangesTheRuns()
    {
        var faults = new ConcurrentQueue<string>();
        var count = 0;
        Parallel.ForEach(PhraseCombinations.Intervals, interval =>
        {
            foreach (var other in Clauses.Prepend(""))
            {
                var without = Runs($"{interval} {other}".Trim());
                foreach (var clause in Clauses.Where(clause => clause != other && without is not null))
                {
                    var phrase = $"{interval} {clause} {other}".Trim();
                    if (Runs(phrase) is not { } with)
                    {
                        continue;
                    }

                    Interlocked.Increment(ref count);
                    if (IsSame(with, without!) && !OnlySaysSo.Any(known => Regex.IsMatch(clause, known.Clause) && Regex.IsMatch(interval, known.Intervals)))
                    {
                        faults.Enqueue($"'{phrase}' runs like '{interval} {other}'");
                    }
                }
            }
        });

        Assert.That(faults, Is.Empty, $"{faults.Count} faults");
        Assert.That(count, Is.GreaterThan(4000));
    }

    /// <param name="Cron">When it runs, if cron can say it</param>
    /// <param name="Trigger">Otherwise the rule or interval of Quartz, with its start</param>
    private sealed record PhraseRuns(CronSchedule? Cron, string? Trigger);

    private static bool IsSame(PhraseRuns first, PhraseRuns second) =>
        first.Cron is not null && second.Cron is not null ? first.Cron.HasSameFireTimes(second.Cron) : first.Cron is null && second.Cron is null && first.Trigger == second.Trigger;

    private static PhraseRuns? Runs(string phrase)
    {
        if (QuartzConverting.ConvertToTrigger(phrase) is not ParseResult<TriggerBuilder<IJob>>.Success success)
        {
            return null;
        }

        return success.Value.Build() switch
        {
            ICronTrigger => new PhraseRuns(Cron(phrase), null),
            IRecurrenceTrigger rule => new PhraseRuns(null, $"{rule.RecurrenceRule} from {Start(rule)}"),
            ICalendarIntervalTrigger interval => new PhraseRuns(null, $"{interval.RepeatInterval} {interval.RepeatIntervalUnit} from {Start(interval)}"),
            var trigger => throw new InvalidOperationException($"Unknown trigger: {trigger.GetType().Name}")
        };

        // A trigger without a start of its own starts now, in the time of the computer
        string Start(ITrigger trigger) =>
            QuartzConverting.NeedsStartTime(QuartzConverting.Accept(phrase)) ? $"{trigger.StartTimeUtc:u}" : "its creation";
    }

    private static CronSchedule? Cron(string phrase) =>
        new NaturalLanguageParser().Parse(phrase, new ScheduleParserOptions { TimeZone = DateTimeZone.Utc }) is ParseResult<HumanCron.Models.Internal.ScheduleSpec>.Success(var spec) &&
        CronScheduleCompiler.Compile(spec) is ParseResult<CronSchedule>.Success(var schedule)
            ? schedule.RunBy(CronDialect.Quartz)
            : null;
}
