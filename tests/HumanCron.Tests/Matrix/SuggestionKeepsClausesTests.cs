using HumanCron.Cron;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using NodaTime;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace HumanCron.Tests.Matrix;

/// <summary>
/// Whoever follows a suggestion gets what they wrote, apart from the parts that the message names. A lost "at 9am" would be a schedule at midnight that
/// nothing warns about.
/// </summary>
[TestFixture]
[ByHand]
[Parallelizable(ParallelScope.Children)]
public partial class SuggestionKeepsClausesTests
{
    [Test]
    public void EverySuggestion_KeepsTheClausesThatTheMessageDoesNotName(
        [ValueSource(typeof(EveryScheduler), nameof(EveryScheduler.Names))] string scheduler, [Values] TranslationMode mode)
    {
        var faults = new ConcurrentQueue<string>();
        var count = 0;
        string[] clauses = [.. PhraseCombinations.Clauses, "between the 20th and 10th", "on weekends", "on tuesday-thursday"];
        var phrases = from interval in PhraseCombinations.Intervals
            from first in clauses
            from second in clauses
            select (Clauses: new[] { first, second }, Text: string.Join(' ', new[] { interval, first, second }.Where(part => part != "")));
        Parallel.ForEach(phrases.Concat(SuggestionSweep.Misunderstood.Select(text => (Clauses: Array.Empty<string>(), Text: text))), phrase =>
        {
            if (EveryScheduler.Convert(phrase.Text, scheduler, mode) is not ParseResult<string>.Error error)
            {
                return;
            }

            foreach (var suggestion in SuggestionSweep.Suggestions(error.Message).Where(suggestion => suggestion != phrase.Text))
            {
                Interlocked.Increment(ref count);
                foreach (var clause in phrase.Clauses.Where(clause => clause != "" && !IsNamed(clause, error.Message) && !IsKept(clause, suggestion, phrase.Text)))
                {
                    faults.Enqueue($"'{phrase.Text}' loses '{clause}': {error.Message}");
                }
            }
        });

        Assert.That(faults, Is.Empty, $"{faults.Count} faults of {count}, one for each clause:\n{string.Join('\n', faults.GroupBy(fault => fault[fault.IndexOf(" loses ", StringComparison.Ordinal)..fault.IndexOf("': ", StringComparison.Ordinal)]).Select(group => group.First()))}");
        Assert.That(count, Is.GreaterThan(mode == TranslationMode.Strict ? 1000 : 50));
    }

    /// <summary>
    /// Whether the message speaks about the clause outside of what it suggests
    /// </summary>
    private static bool IsNamed(string clause, string message)
    {
        var suggestions = SuggestionSweep.Suggestions(message);
        var problem = suggestions.Aggregate(message, (text, suggestion) => text.Replace($"\"{suggestion}\"", ""));
        var words = Preposition().Replace(clause, "").Replace("weekdays", "weekday").Replace("weekends", "weekend");

        // Windows such as "between 9am and 5pm" end an hour earlier, which the message says, or it names all times that would run
        return problem.Contains(words, StringComparison.OrdinalIgnoreCase) || (words.Contains("am and ") || words.Contains("pm and ")) && LastHour().IsMatch(problem);
    }

    /// <summary>
    /// Whether the suggestion says the same as the clause, in these or in other words
    /// </summary>
    private static bool IsKept(string clause, string suggestion, string phrase)
    {
        var suggested = Parse(suggestion);
        var asked = Parse($"every {(clause.Contains("of each hour") ? "minute" : "month")} {clause}");
        var schedule = CronScheduleBuilder.Build(suggested);
        var expected = CronScheduleBuilder.Build(asked);
        return clause switch
        {
            _ when asked.Year is not null => suggested.Year == asked.Year,
            _ when asked.TimeOfDay is { } time => schedule.Hours.Values(0, 23).Contains(time.Hour) && (schedule.Minutes.Values(0, 59).Contains(time.Minute) || phrase.Contains("minutes ") || phrase.Contains("of each hour")), // those of the named minutes
            _ when asked.HourList is not null || asked.HourStart is not null => schedule.Hours.Values(0, 23).SequenceEqual(expected.Hours.Values(0, 23)) ||
                (asked.HourStart is not null && (suggested.HourStart, suggested.HourEnd) == (asked.HourStart, asked.HourEnd)),
            _ when asked.MinuteList is not null || asked.MinuteStart is not null => schedule.Minutes.Values(0, 59).SequenceEqual(expected.Minutes.Values(0, 59)) ||
                (asked.MinuteStart is not null && (suggested.MinuteStart, suggested.MinuteEnd) == (asked.MinuteStart, asked.MinuteEnd)), // in steps
            _ when PhraseWriter.Weekdays(asked) is { } weekdays => PhraseWriter.Weekdays(suggested) == weekdays || (suggested.DayOfWeek is not null && suggested.DayOfWeek == asked.DayOfWeek),
            _ when asked.DayStart is not null => (suggested.DayStart, suggested.DayEnd) == (asked.DayStart, asked.DayEnd),
            _ when PhraseWriter.Day(asked) is not null => schedule.Day == expected.Day && (asked.Month is MonthSpecifier.None || SameMonths()),
            _ => SameMonths()
        };

        bool SameMonths() => schedule.Months.Values(1, 12).SequenceEqual(expected.Months.Values(1, 12));
    }

    private static ScheduleSpec Parse(string phrase)
    {
        var result = new NaturalLanguageParser().Parse(phrase, new ScheduleParserOptions { TimeZone = DateTimeZone.Utc, Mode = TranslationMode.Relaxed });

        Assert.That(result, Is.TypeOf<ParseResult<ScheduleSpec>.Success>(), $"'{phrase}': {result}");
        return ((ParseResult<ScheduleSpec>.Success)result).Value;
    }

    [GeneratedRegex("leaves? out the last hour|It would run .* from ")]
    private static partial Regex LastHour();

    [GeneratedRegex("^(?:on|at|in|between)(?: the)? | of each hour$")]
    private static partial Regex Preposition();
}
