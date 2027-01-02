using HumanCron.Cron;
using HumanCron.Cron.Relaxed;
using HumanCron.Models;
using HumanCron.Parsing;
using HumanCron.Tests.Parsing;

namespace HumanCron.Tests.Cron;

/// <summary>
/// Relaxes a phrase for one scheduler, and writes the result as its cron text
/// </summary>
internal static class Relaxing
{
    public static RelaxedSchedule Relax(string phrase, CronDialect dialect) =>
        ScheduleRelaxer.Relax(PhraseParsing.Accept(phrase, TranslationMode.Relaxed), dialect);

    public static string Cron(string phrase, CronDialect dialect) => Render(Relax(phrase, dialect).Schedule, dialect, phrase);

    /// <summary>
    /// The warnings when no time zone changes the schedule too
    /// </summary>
    public static IReadOnlyList<ParseWarning> Warnings(this RelaxedSchedule relaxed) =>
        new Adjustment(relaxed.Problems, ScheduleDescription.Describe(relaxed.Schedule, relaxed.NamesMidnight)).Warnings;

    public static IReadOnlyList<string> Messages(string phrase, CronDialect dialect) =>
        Relax(phrase, dialect).Warnings().Select(warning => warning.Message).ToList();

    public static string Render(CronSchedule schedule, CronDialect dialect, string phrase)
    {
        var result = CronRenderer.Render(schedule, dialect);

        Assert.That(result, Is.TypeOf<ParseResult<string>.Success>(), $"'{phrase}' for {dialect.Name}: {result}");
        return ((ParseResult<string>.Success)result).Value;
    }
}
