using HumanCron.Abstractions;
using HumanCron.Cron;
using HumanCron.Models;
using HumanCron.Models.Internal;
using NodaTime;
using System;

namespace HumanCron.Parsing;

/// <summary>
/// Parses natural language schedule descriptions into ScheduleSpec.
/// Every word must be used. Text that no clause uses is an error that quotes the text.
/// INTERNAL: Used internally by converters
/// </summary>
internal sealed class NaturalLanguageParser : IScheduleParser
{
    public ParseResult<ScheduleSpec> Parse(string naturalLanguage, ScheduleParserOptions options, SuggestionTarget? target = null)
    {
        target ??= SuggestionTarget.Any;
        if (string.IsNullOrWhiteSpace(naturalLanguage))
        {
            return new ParseResult<ScheduleSpec>.Error("Input cannot be empty", ParseErrorReason.NotUnderstood);
        }

        var text = naturalLanguage.Trim();
        if (text.EndsWith('.'))
        {
            text = text[..^1]; // the end of a sentence, not a word
        }

        var phrase = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        return Read(phrase, options.TimeZone, options.Mode, target) switch
        {
            ParseResult<ScheduleSpec>.Error error => AddSuggestion(error, phrase, options.TimeZone, target),
            var result => result
        };
    }

    private static ParseResult<ScheduleSpec> Read(string phrase, DateTimeZone timeZone, TranslationMode mode, SuggestionTarget target)
    {
        if (!phrase.StartsWith("every", StringComparison.OrdinalIgnoreCase) &&
            !phrase.StartsWith("on ", StringComparison.OrdinalIgnoreCase))
        {
            return new ParseResult<ScheduleSpec>.Error(
                "All schedules must start with 'every' or 'on'. For example: 'every 30 minutes', 'every day', 'on january 15th'",
                ParseErrorReason.NotUnderstood);
        }

        return PhraseReader.Read(phrase, timeZone) switch
        {
            ParseResult<ClausePhrase>.Success(var clauses) => PhraseRules.Apply(clauses, mode, target),
            ParseResult<ClausePhrase>.Error error =>
                new ParseResult<ScheduleSpec>.Error(error.Message, error.Reason, error.Exception),
            var result => throw new InvalidOperationException($"Unknown parse result: {result.GetType().Name}")
        };
    }

    /// <summary>
    /// Say what to write instead, but only when that phrase works
    /// </summary>
    private static ParseResult<ScheduleSpec> AddSuggestion(
        ParseResult<ScheduleSpec>.Error error, string phrase, DateTimeZone timeZone, SuggestionTarget target)
    {
        var suggestion = NearMissRewriter.Rewrite(phrase);

        return Read(suggestion, timeZone, TranslationMode.Strict, target) is ParseResult<ScheduleSpec>.Success && target.CanRun(suggestion)
            ? error with { Message = $"{error.Message} Try \"{suggestion}\"." }
            : error;
    }
}
