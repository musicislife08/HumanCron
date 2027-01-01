using HumanCron.Abstractions;
using HumanCron.Cron;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;

namespace HumanCron.Tests.Parsing;

/// <summary>
/// The real parser with one warning added, because nothing produces warnings yet.
/// </summary>
internal sealed class WarningScheduleParser : IScheduleParser
{
    internal static readonly ParseWarning Warning = new(ParseWarningKind.Adjusted, "test warning");

    public ParseResult<ScheduleSpec> Parse(string naturalLanguage, ScheduleParserOptions options, SuggestionTarget? target = null)
    {
        var result = new NaturalLanguageParser().Parse(naturalLanguage, options, target);

        return result is ParseResult<ScheduleSpec>.Success success
            ? success with { Warnings = [Warning] }
            : result;
    }
}
