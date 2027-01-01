using HumanCron.Abstractions;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using HumanCron.Validation;
using System;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// The steps from a phrase to a schedule that are the same for every scheduler: check the text, read it, and make
/// sure that messages only suggest phrases that work there
/// </summary>
/// <typeparam name="T">What the scheduler needs, such as cron text</typeparam>
/// <param name="parser">Reads the phrase</param>
/// <param name="dialect">What the scheduler's cron text can say</param>
/// <param name="translate">
/// Turns the parsed phrase into the result, for a mode. It must check the floor, when there is one, against the schedule
/// that runs. Nothing else checks it. In relaxed mode, that is the only reason to refuse.
/// </param>
internal sealed class PhraseTranslator<T>(
    IScheduleParser parser,
    CronDialect dialect,
    Func<ScheduleSpec, TranslationMode, SuggestionTarget, MinIntervalFloor?, ParseResult<T>> translate)
{
    public ParseResult<T> Translate(string phrase, ScheduleParserOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(phrase))
        {
            return new ParseResult<T>.Error("Natural language input cannot be empty", ParseErrorReason.NotUnderstood);
        }

        return phrase.Length > CronTranslator.MaxInputLength
            ? new ParseResult<T>.Error(
                $"Natural language input exceeds maximum length of {CronTranslator.MaxInputLength} characters", ParseErrorReason.NotUnderstood)
            : Translate(phrase, options, CreateTarget(options));
    }

    /// <summary>
    /// For schedules that were not written as a phrase, such as those of the fluent builder. Always strict, because their
    /// callers cannot see warnings.
    /// </summary>
    public ParseResult<T> Translate(ScheduleSpec spec) =>
        translate(spec, TranslationMode.Strict, CreateTarget(new ScheduleParserOptions { TimeZone = spec.TimeZone }), null);

    /// <summary>
    /// A suggestion must work in the same zones and above the same floor. It is checked by converting it,
    /// and a conversion that only checks looks for no further suggestions.
    /// </summary>
    private SuggestionTarget CreateTarget(ScheduleParserOptions options)
    {
        var check = new SuggestionTarget(dialect, _ => false);
        var suggestionOptions = options with { Mode = TranslationMode.Strict };
        return new SuggestionTarget(dialect, phrase => Translate(phrase, suggestionOptions, check) is ParseResult<T>.Success);
    }

    private ParseResult<T> Translate(string phrase, ScheduleParserOptions options, SuggestionTarget target)
    {
        var floor = options.MinInterval is { } minInterval ? new MinIntervalFloor(minInterval, phrase) : null;
        var parseResult = parser.Parse(phrase, options, target);
        if (parseResult is not ParseResult<ScheduleSpec>.Success parsed)
        {
            var error = (ParseResult<ScheduleSpec>.Error)parseResult;
            return new ParseResult<T>.Error(error.Message, error.Reason, error.Exception);
        }

        var result = translate(parsed.Value, options.Mode, target, floor);
        return result is ParseResult<T>.Success success
            ? success with { Warnings = [.. parsed.Warnings.Concat(success.Warnings).Distinct()] }
            : result;
    }
}
