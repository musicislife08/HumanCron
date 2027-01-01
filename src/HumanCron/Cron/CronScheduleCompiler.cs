using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Turns a parsed phrase into exactly when it runs, or an error when cron cannot say it exactly.
/// Knows no scheduler: a schedule with a last day, a year or seconds compiles, and the scheduler's
/// renderer refuses what it lacks.
/// </summary>
internal static class CronScheduleCompiler
{
    /// <summary>Two parts of a phrase can each need other wording, such as the interval and the closing hour</summary>
    private const int MostCorrections = 3;

    public static ParseResult<CronSchedule> Compile(ScheduleSpec spec)
    {
        if (CompileRules.FindProblem(spec) is not { } refusal)
        {
            return new ParseResult<CronSchedule>.Success(CronScheduleBuilder.Build(spec));
        }

        var suggestions = refusal.Alternatives.Select(Suggest).OfType<string>().Distinct().ToList();
        var message = suggestions.Count == 0
            ? refusal.Problem
            : $"{refusal.Problem} {refusal.Lead} {string.Join(" or ", suggestions.Select(phrase => $"\"{phrase}\""))}.";

        return new ParseResult<CronSchedule>.Error(message, ParseErrorReason.NotSupportedByTarget);
    }

    /// <summary>
    /// A phrase for the alternative, or null unless the phrase reads back as exactly that schedule
    /// </summary>
    private static string? Suggest(ScheduleSpec alternative)
    {
        for (var corrections = 0; CompileRules.FindProblem(alternative) is { } refusal; corrections++)
        {
            if (corrections == MostCorrections || refusal.LeavesOutAPart || refusal.Alternatives.Count == 0)
            {
                return null;
            }

            alternative = refusal.Alternatives[0];
        }

        var phrase = PhraseWriter.Write(alternative);
        var options = new ScheduleParserOptions { TimeZone = alternative.TimeZone };

        return new NaturalLanguageParser().Parse(phrase, options) is ParseResult<ScheduleSpec>.Success(var read) &&
               CompileRules.FindProblem(read) is null &&
               CronScheduleBuilder.Build(read).HasSameFireTimes(CronScheduleBuilder.Build(alternative))
            ? phrase
            : null;
    }
}
