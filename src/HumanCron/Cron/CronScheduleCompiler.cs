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
    public static ParseResult<CronSchedule> Compile(ScheduleSpec spec)
    {
        spec = IntervalUnits.Simplify(spec);
        if (CompileRules.FindProblem(spec) is not { } refusal)
        {
            return new ParseResult<CronSchedule>.Success(CronScheduleBuilder.Build(spec));
        }

        var suggestions = refusal.Alternatives.Select(Suggest).OfType<PhraseSuggestion>().ToList();
        var message = suggestions.Count == 0
            ? refusal.Problem
            : $"{refusal.Problem} {refusal.Lead} {string.Join(" or ", suggestions.Select(suggestion => $"\"{suggestion.Phrase}\""))}.";
        var notes = suggestions.Select(suggestion => suggestion.Note).OfType<string>().Distinct();

        return new ParseResult<CronSchedule>.Error(
            string.Join(' ', notes.Prepend(message)), ParseErrorReason.NotSupportedByTarget);
    }

    /// <summary>
    /// A phrase for the alternative, or null unless the phrase reads back as exactly that schedule.
    /// An alternative with a problem of its own is corrected once, when a note can say what that changes.
    /// </summary>
    private static PhraseSuggestion? Suggest(ScheduleSpec alternative)
    {
        string? note = null;
        if (CompileRules.FindProblem(alternative) is { } refusal)
        {
            if (refusal.Note is null || refusal.Alternatives is not [var corrected, ..] || CompileRules.FindProblem(corrected) is not null)
            {
                return null;
            }

            alternative = corrected;
            note = refusal.Note;
        }

        var phrase = PhraseWriter.Write(alternative);
        var options = new ScheduleParserOptions { TimeZone = alternative.TimeZone };

        return new NaturalLanguageParser().Parse(phrase, options) is ParseResult<ScheduleSpec>.Success(var read) &&
               CompileRules.FindProblem(read) is null &&
               CronScheduleBuilder.Build(read).HasSameFireTimes(CronScheduleBuilder.Build(alternative))
            ? new PhraseSuggestion(phrase, note)
            : null;
    }
}
