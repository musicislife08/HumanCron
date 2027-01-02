using HumanCron.Cron;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using HumanCron.Tests.Parsing;
using System.Text.RegularExpressions;

namespace HumanCron.Tests.Cron;

/// <summary>
/// Compiles a phrase and asserts whether it was accepted, so that tests can check the outcome directly
/// </summary>
internal static partial class Compiling
{
    public static CronSchedule Accept(string phrase, TranslationMode mode = TranslationMode.Strict) =>
        Accept(PhraseParsing.Accept(phrase, mode), phrase);

    public static CronSchedule Accept(ScheduleSpec spec, string description = "spec")
    {
        var result = CronScheduleCompiler.Compile(spec);

        Assert.That(result, Is.TypeOf<ParseResult<CronSchedule>.Success>(), $"'{description}': {result}");
        return ((ParseResult<CronSchedule>.Success)result).Value;
    }

    public static string Refuse(string phrase, TranslationMode mode = TranslationMode.Strict) =>
        Refuse(PhraseParsing.Accept(phrase, mode), phrase);

    public static string Refuse(ScheduleSpec spec, string description = "spec")
    {
        var result = CronScheduleCompiler.Compile(spec);

        Assert.That(result, Is.TypeOf<ParseResult<CronSchedule>.Error>(), $"'{description}': {result}");
        var error = (ParseResult<CronSchedule>.Error)result;
        Assert.That(error.Reason, Is.EqualTo(ParseErrorReason.NotSupportedByTarget));
        return error.Message;
    }

    /// <summary>
    /// The phrases a message tells the user to write
    /// </summary>
    public static IReadOnlyList<string> Suggestions(string message) =>
        Suggestion().Matches(message).Select(match => match.Groups["phrase"].Value).ToList();

    [GeneratedRegex("""(?<=(?:[Uu]se|run is|example|Try|" or) ")(?<phrase>every [^"]+)(?="(?: or|\.))""")]
    private static partial Regex Suggestion();
}
