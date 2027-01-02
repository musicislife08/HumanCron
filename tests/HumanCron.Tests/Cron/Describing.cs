using HumanCron.Cron;
using HumanCron.Models;

namespace HumanCron.Tests.Cron;

/// <summary>
/// Describes cron text and asserts whether it was accepted, so that tests can check the outcome directly
/// </summary>
internal static class Describing
{
    public static ParseResult<string> Describe(string cron, CronDialect dialect) => CronReader.Read(cron, dialect) switch
    {
        ParseResult<CronSchedule>.Success(var schedule) => CronDescriber.Describe(schedule, dialect),
        ParseResult<CronSchedule>.Error error => new ParseResult<string>.Error(error.Message, error.Reason),
        var result => throw new InvalidOperationException($"{result}")
    };

    public static ParseResult<string>.Success Accept(string cron, CronDialect dialect)
    {
        var result = Describe(cron, dialect);

        Assert.That(result, Is.TypeOf<ParseResult<string>.Success>(), $"{dialect.Name} '{cron}': {result}");
        return (ParseResult<string>.Success)result;
    }

    public static string Refuse(string cron, CronDialect dialect, ParseErrorReason reason = ParseErrorReason.NotSupportedByTarget)
    {
        var result = Describe(cron, dialect);

        Assert.That(result, Is.TypeOf<ParseResult<string>.Error>(), $"{dialect.Name} '{cron}': {result}");
        var error = (ParseResult<string>.Error)result;
        Assert.That(error.Reason, Is.EqualTo(reason), error.Message);
        return error.Message;
    }
}
