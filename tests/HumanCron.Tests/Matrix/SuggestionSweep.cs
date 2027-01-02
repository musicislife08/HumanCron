using HumanCron.Models;
using System.Text.RegularExpressions;

namespace HumanCron.Tests.Matrix;

/// <summary>
/// Checks that every phrase a refusal tells the user to write works, for any target: pass the target's converter
/// </summary>
internal static partial class SuggestionSweep
{
    /// <summary>Phrases the parser refuses, where it guesses or offers a choice</summary>
    public static readonly string[] Misunderstood =
    [
        "banana", "every banana", "on monday", "on weekends at 9am", "every day at 9am and 5pm", "every monday and thursday at 9am",
        "every day between tuesday and thursday", "every month on last friday and at 9am", "every day in sept on last day",
        "on last day and", "everyday in year 2027", "every 5 seconds at minutes 0 and 30", "every month on 1st monday in sept",
        "every month on monday", "every month on monday in january", "every month on weekdays", "every month on weekends",
        "every 5 months on monday", "every 3 months on friday", "every year on monday", "every year on weekdays in june",
        "every 2 years on monday", "every month in january", "every 5 months in january", "every day on last day", "on 15 every day",
        "every 2 weeks on last friday", "every month on last day on monday", "every month on the 15th on monday",
        "every hour between 0 and 30 of each hour", "every month on tuesday-thursday"
    ];

    /// <param name="phrases">Phrases to convert, of which at least some are refused with a suggestion</param>
    /// <param name="convert">The target's conversion, with the same options for the phrase and its suggestions</param>
    /// <returns>The number of suggestions checked, so that a test can require some</returns>
    public static int Check<T>(IEnumerable<string> phrases, Func<string, ParseResult<T>> convert)
    {
        var count = 0;
        Dictionary<string, ParseResult<T>> results = [];
        foreach (var phrase in phrases)
        {
            if (convert(phrase) is not ParseResult<T>.Error error)
            {
                continue;
            }

            foreach (var suggestion in Suggestions(error.Message))
            {
                count++;
                if (!results.TryGetValue(suggestion, out var result))
                {
                    results[suggestion] = result = convert(suggestion);
                }

                Assert.That(result, Is.TypeOf<ParseResult<T>.Success>(), $"'{phrase}': {error.Message}\n'{suggestion}': {result}");
            }

            // A quoted phrase at the end is a suggestion, unless the message only repeats the user's words
            if (Regex.IsMatch(error.Message, "\"every [^\"]+\"\\.$") && Suggestions(error.Message).Count == 0)
            {
                Assert.Fail($"The sweep misses the suggestion in: {error.Message}");
            }
        }

        return count;
    }

    /// <summary>
    /// The quoted phrases after words such as "Try", "use" or "for example", up to the end of that sentence
    /// </summary>
    public static IReadOnlyList<string> Suggestions(string message) =>
        Lead().Matches(message).SelectMany(lead => Quoted().Matches(lead.Value)).Select(quoted => quoted.Groups["phrase"].Value)
            .Where(phrase => phrase.StartsWith("every ", StringComparison.Ordinal) || phrase.StartsWith("on ", StringComparison.Ordinal))
            .Distinct().ToList();

    [GeneratedRegex("""(?:Try|[Uu]se|[Ff]or example|run is|like|instead)\b[^"']*(?:["'][^"']+["'][^"'.]*)+""")]
    private static partial Regex Lead();

    [GeneratedRegex("""["'](?<phrase>[^"']+)["']""")]
    private static partial Regex Quoted();
}
