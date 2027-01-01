using HumanCron.Abstractions;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Validation;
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
    public ParseResult<ScheduleSpec> Parse(string naturalLanguage, ScheduleParserOptions options)
    {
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

        return Read(phrase, options.TimeZone, options.Mode) switch
        {
            ParseResult<ScheduleSpec>.Success parsed => ApplyMinIntervalFloor(parsed, naturalLanguage, options),
            ParseResult<ScheduleSpec>.Error error => AddSuggestion(error, phrase, options.TimeZone),
            var result => result
        };
    }

    private static ParseResult<ScheduleSpec> Read(string phrase, DateTimeZone timeZone, TranslationMode mode)
    {
        if (!phrase.StartsWith("every", StringComparison.OrdinalIgnoreCase) &&
            !phrase.StartsWith("on ", StringComparison.OrdinalIgnoreCase))
        {
            return new ParseResult<ScheduleSpec>.Error(
                "All schedules must start with 'every' or 'on'. For example: 'every 30 minutes', 'every day', 'on last day in january'",
                ParseErrorReason.NotUnderstood);
        }

        return PhraseReader.Read(phrase, timeZone) switch
        {
            ParseResult<ClausePhrase>.Success(var clauses) => PhraseRules.Apply(clauses, mode),
            ParseResult<ClausePhrase>.Error error =>
                new ParseResult<ScheduleSpec>.Error(error.Message, error.Reason, error.Exception),
            var result => throw new InvalidOperationException($"Unknown parse result: {result.GetType().Name}")
        };
    }

    /// <summary>
    /// Say what to write instead, but only when that phrase works
    /// </summary>
    private static ParseResult<ScheduleSpec> AddSuggestion(ParseResult<ScheduleSpec>.Error error, string phrase, DateTimeZone timeZone)
    {
        var suggestion = NearMissRewriter.Rewrite(phrase);

        return Read(suggestion, timeZone, TranslationMode.Strict) is ParseResult<ScheduleSpec>.Success
            ? error with { Message = $"{error.Message} Try \"{suggestion}\"." }
            : error;
    }

    /// <summary>
    /// Enforces ScheduleParserOptions.MinInterval (if set). In relaxed mode the schedule that will run can
    /// differ from the phrase, so the converter checks the final schedule instead.
    /// </summary>
    private static ParseResult<ScheduleSpec> ApplyMinIntervalFloor(
        ParseResult<ScheduleSpec>.Success parsed, string naturalLanguage, ScheduleParserOptions options)
    {
        if (options.Mode == TranslationMode.Strict && options.MinInterval is { } minInterval &&
            TightestGapCalculator.Calculate(parsed.Value) < minInterval)
        {
            return new ParseResult<ScheduleSpec>.Error(
                $"'{naturalLanguage}' runs more often than the minimum allowed interval of {FormatFloor(minInterval)}",
                ParseErrorReason.BelowMinInterval);
        }

        return parsed;
    }

    /// <summary>
    /// Format a TimeSpan floor value for the MinInterval violation error message, in the
    /// largest whole unit that evenly divides it (e.g. 15 minutes, 2 hours, 1 day).
    /// Not a general-purpose duration formatter - scoped to this one error message.
    /// </summary>
    private static string FormatFloor(TimeSpan floor)
    {
        if (floor.Ticks % TimeSpan.TicksPerDay == 0 && floor.Ticks / TimeSpan.TicksPerDay >= 1)
        {
            var days = floor.Ticks / TimeSpan.TicksPerDay;
            return days == 1 ? "1 day" : $"{days} days";
        }

        if (floor.Ticks % TimeSpan.TicksPerHour == 0 && floor.Ticks / TimeSpan.TicksPerHour >= 1)
        {
            var hours = floor.Ticks / TimeSpan.TicksPerHour;
            return hours == 1 ? "1 hour" : $"{hours} hours";
        }

        if (floor.Ticks % TimeSpan.TicksPerMinute == 0 && floor.Ticks / TimeSpan.TicksPerMinute >= 1)
        {
            var minutes = floor.Ticks / TimeSpan.TicksPerMinute;
            return minutes == 1 ? "1 minute" : $"{minutes} minutes";
        }

        var seconds = (long)floor.TotalSeconds;
        return seconds == 1 ? "1 second" : $"{seconds} seconds";
    }
}
