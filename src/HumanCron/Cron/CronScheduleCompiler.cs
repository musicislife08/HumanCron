using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Turns a parsed phrase into exactly when it runs, or an error when cron cannot say it exactly.
/// A schedule with a last day, a year or seconds compiles for every target, and the renderer refuses what the
/// target lacks. The target only decides what an error says and suggests.
/// </summary>
internal static class CronScheduleCompiler
{
    /// <param name="spec">The parsed phrase</param>
    /// <param name="target">Where it will run, or null when that is not known</param>
    public static ParseResult<CronSchedule> Compile(ScheduleSpec spec, SuggestionTarget? target = null)
    {
        target ??= SuggestionTarget.Any;
        spec = IntervalUnits.Simplify(spec);
        if (CompileRules.FindProblem(spec, target) is not { } refusal)
        {
            return new ParseResult<CronSchedule>.Success(CronScheduleBuilder.Build(spec));
        }

        return new ParseResult<CronSchedule>.Error(Explain(refusal, spec, target), ParseErrorReason.NotSupportedByTarget);
    }

    /// <summary>
    /// The message of a refusal, with those of its alternatives that work on the target
    /// </summary>
    public static string Explain(CompileRefusal refusal, ScheduleSpec spec, SuggestionTarget target)
    {
        // Another interval or day does not help when the target lacks a part of the phrase.
        if (CompileRules.FindUnsupportedPart(spec, target) is { } unsupported)
        {
            return unsupported;
        }

        var suggestions = refusal.Alternatives.Select(alternative => Suggest(alternative, target)).OfType<PhraseSuggestion>().ToList();
        var message = suggestions.Count == 0
            ? refusal.Problem
            : $"{refusal.Problem} {refusal.Lead} {string.Join(" or ", suggestions.Select(suggestion => $"\"{suggestion.Phrase}\""))}.";
        var notes = suggestions.Select(suggestion => suggestion.Note).OfType<string>().Distinct();

        return string.Join(' ', notes.Prepend(message));
    }

    /// <summary>
    /// A phrase for the alternative, or null unless it reads back as exactly that schedule and the target runs it.
    /// An alternative with a problem of its own is corrected once, when a note can say what that changes.
    /// </summary>
    private static PhraseSuggestion? Suggest(ScheduleSpec alternative, SuggestionTarget target)
    {
        string? note = null;
        alternative = IntervalUnits.Simplify(alternative);
        if (FindProblem(alternative, target) is { } refusal)
        {
            if (refusal.Note is null || refusal.Alternatives is not [var corrected, ..] || FindProblem(corrected, target) is not null)
            {
                return null;
            }

            alternative = corrected;
            note = refusal.Note;
        }

        var phrase = PhraseWriter.Write(alternative);
        var options = new ScheduleParserOptions { TimeZone = alternative.TimeZone };

        return new NaturalLanguageParser().Parse(phrase, options) is ParseResult<ScheduleSpec>.Success(var read) &&
               FindProblem(read, target) is null &&
               read.Interval == alternative.Interval && read.Unit == alternative.Unit &&
               CronScheduleBuilder.Build(read).HasSameFireTimes(CronScheduleBuilder.Build(alternative)) &&
               target.CanRun(phrase)
            ? new PhraseSuggestion(phrase, note)
            : null;
    }

    /// <summary>
    /// The problem of an alternative. An uneven interval is none when the target runs it without cron.
    /// </summary>
    private static CompileRefusal? FindProblem(ScheduleSpec spec, SuggestionTarget target) =>
        target.RunsUnevenIntervals && !CompileRules.IsEven(spec)
            ? CompileRules.FindContradiction(spec, target) ?? CompileRules.FindProblemInResult(spec, CronScheduleBuilder.Build(spec), target)
            : CompileRules.FindProblem(spec, target);
}
