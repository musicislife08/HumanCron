using HumanCron.Cron;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;

namespace HumanCron.Abstractions;

/// <summary>
/// Parses natural language text into format-agnostic ScheduleSpec
/// INTERNAL: Used internally by converters
/// </summary>
/// <example>
/// <code>
/// var parser = new NaturalLanguageParser();
/// var options = new ScheduleParserOptions { TimeZone = DateTimeZone.Utc };
///
/// // Simple interval
/// var result1 = parser.Parse("every 30 minutes", options);  // Every 30 minutes
///
/// // Interval with time
/// var result2 = parser.Parse("every day at 2pm", options);  // Daily at 2pm UTC
///
/// // Pattern matching on result
/// var schedule = result2 switch
/// {
///     ParseResult&lt;ScheduleSpec&gt;.Success(var spec) => ConvertToCron(spec),
///     ParseResult&lt;ScheduleSpec&gt;.Error error => throw new Exception(error.Message),
///     _ => throw new InvalidOperationException()
/// };
/// </code>
/// </example>
internal interface IScheduleParser
{
    /// <summary>
    /// Parse natural language text (e.g., "every day at 2pm") into ScheduleSpec
    /// </summary>
    /// <param name="naturalLanguage">Natural language schedule description (e.g., "every 30 minutes", "every day at 2pm")</param>
    /// <param name="options">
    /// The timezone and the mode. The parser does not check <see cref="ScheduleParserOptions.MinInterval"/>, because it does not
    /// know what will run. Every converter must check it.
    /// </param>
    /// <param name="target">Where the phrase will run, so that errors suggest only what works there. Null when that is not known.</param>
    /// <returns>Success with ScheduleSpec if parsing succeeded, Error with message if parsing failed</returns>
    ParseResult<ScheduleSpec> Parse(string naturalLanguage, ScheduleParserOptions options, SuggestionTarget? target = null);
}
