using HumanCron.Models;
using HumanCron.Parsing;
using HumanCron.Tests.Converters;
using HumanCron.Tests.Cron;
using HumanCron.Tests.Engines;
using NodaTime;

namespace HumanCron.Tests.Matrix;

/// <summary>
/// Every phrase of the matrix as Hangfire cron: the exact text, or a refusal. Accepted text runs through Hangfire's
/// own parser and must run exactly when the compiled model says.
/// </summary>
[TestFixture]
public class HangfireMatrixTests
{
    private static readonly string[][] SpecialDays =
    [
        ["every month on 1st monday at 9am", "0 9 * * 1#1"],
        ["every month on 5th monday at 9am", "0 9 * * 1#5"],
        ["every month on 2nd sunday at 9am", "0 9 * * 0#2"],
        ["every month on last sunday at 9am", "0 9 * * 0L"],
        ["every month on weekday nearest the 1st at 9am", "0 9 1W * *"],
        ["every month on weekday nearest the 31st at 9am", "0 9 31W * *"],
        ["on last friday in january at 9am", "0 9 * 1 5L"],
    ];

    private static IEnumerable<string[]> AcceptedRows() =>
        PhraseRows.Documented.Concat(PhraseRows.Seconds).Concat(SpecialDays).Select(row => new[] { row[0], row[1] })
            .Concat(PhraseRows.QuartzAndHangfireOnly.Select(row => new[] { row[0], row[2] }));

    private static IEnumerable<TestCaseData> ExactRows() => AcceptedRows().Select(row => new TestCaseData(row[0], row[1]));

    private static IEnumerable<string> RefusedPhrases() =>
        PhraseRows.QuartzOnly.Concat(PhraseRows.CalendarIntervals).Select(row => row[0])
            .Concat(PhraseRows.CalendarRefusals)
            .Concat(["every 45 seconds", "every 45 minutes", "every 2 days", "every 5 months", "every month on last day in year 2027"]);

    private static IEnumerable<string> NotUnderstoodPhrases() => PhraseRows.NotUnderstood.Select(row => row[0]);

    private static IEnumerable<TestCaseData> EngineRows() =>
        from row in AcceptedRows()
        from zone in new[] { "America/New_York", "America/Phoenix" }
        select new TestCaseData(row[0], zone);

    [TestCaseSource(nameof(ExactRows))]
    public void Accepted_IsExact(string phrase, string cron) =>
        Assert.That(HangfireConverting.Accept(phrase).Value, Is.EqualTo(cron));

    [Test]
    public void WhatHangfireLacks_IsRefused(
        [ValueSource(nameof(RefusedPhrases))] string phrase, [Values] TranslationMode mode) =>
        Assert.That(HangfireConverting.Refuse(phrase, mode: mode), Does.Contain("Hangfire"));

    [TestCaseSource(typeof(PhraseRows), nameof(PhraseRows.ExactOrRefused))]
    public void Undocumented_IsExactOrRefused(string phrase, string cron, string _)
    {
        if (HangfireConverting.Convert(phrase) is ParseResult<string>.Success success)
        {
            Assert.That(success.Value, Is.EqualTo(cron));
        }
    }

    [Test]
    public void TextThatIsNotAPhrase_IsNotUnderstood([ValueSource(nameof(NotUnderstoodPhrases))] string phrase) =>
        HangfireConverting.Refuse(phrase, ParseErrorReason.NotUnderstood);

    [Test]
    public void PhrasesNoTargetCanRun_AreRefused()
    {
        foreach (var row in PhraseRows.NotSupportedByTarget)
        {
            Assert.That(HangfireConverting.Refuse(row[0]), Does.Contain(row[1]));
        }
    }

    /// <summary>
    /// Hangfire keeps the zone with the job. Most of these would need another day, or a warning, if they were moved.
    /// </summary>
    [Test]
    public void TimeZoneOfTheOptions_ChangesNothing(
        [Values("every day at 9am", "every monday at 11pm", "every month on the 1st at 1am", "every month on last day at 11pm", "every hour")] string phrase,
        [Values("America/Phoenix", "America/New_York", "Asia/Kolkata", "Pacific/Kiritimati")] string user)
    {
        var result = HangfireConverting.Accept(phrase, user);

        Assert.That(result.Value, Is.EqualTo(HangfireConverting.Accept(phrase).Value));
        Assert.That(result.Warnings, Is.Empty);
    }

    [Test]
    public void NearestWeekday_SkipsMonthsWithoutThatDayAndSaysSo()
    {
        var result = HangfireConverting.Accept("every month on weekday nearest the 31st at 9am");

        Assert.That(result.Warnings, Is.EqualTo(new[]
        {
            new ParseWarning(
                ParseWarningKind.SkipsDates,
                "There is no 31st in February, April, June, September and November. Those runs are skipped.")
        }));
        Assert.That(new HangfireEngine().Next(result.Value, DateTimeZone.Utc, HangfireConverting.Now, 7), Is.EqualTo(new[]
        {
            new LocalDateTime(2027, 1, 29, 9, 0), new LocalDateTime(2027, 3, 31, 9, 0), new LocalDateTime(2027, 5, 31, 9, 0),
            new LocalDateTime(2027, 7, 30, 9, 0), new LocalDateTime(2027, 8, 31, 9, 0), new LocalDateTime(2027, 10, 29, 9, 0),
            new LocalDateTime(2027, 12, 31, 9, 0),
        }));
    }

    [TestCaseSource(nameof(EngineRows))]
    public void Accepted_RunsWhenThePhraseSays(string phrase, string zoneId)
    {
        var zone = DateTimeZoneProviders.Tzdb[zoneId];
        var cron = HangfireConverting.Accept(phrase, zoneId).Value;

        Assert.That(
            new HangfireEngine().Next(cron, zone, HangfireConverting.Now, 6),
            Is.EqualTo(ModelFireTimes.Next(Compiling.Accept(phrase), HangfireConverting.Now.InZone(zone).LocalDateTime, 6)));
    }

    [TestCaseSource(typeof(PhraseCombinations), nameof(PhraseCombinations.Intervals))]
    public void EveryAcceptedCombination_RunsWhenThePhraseSays(string interval)
    {
        HashSet<string> seen = [];
        foreach (var phrase in PhraseCombinations.StartingWith(interval))
        {
            if (HangfireConverting.Convert(phrase) is not ParseResult<string>.Success(var cron) || !seen.Add(cron))
            {
                continue;
            }

            Assert.That(
                new HangfireEngine().Next(cron, DateTimeZone.Utc, HangfireConverting.Now, 4),
                Is.EqualTo(ModelFireTimes.Next(Compiling.Accept(phrase), HangfireConverting.Now.InUtc().LocalDateTime, 4)),
                $"'{phrase}' became '{cron}'");
        }
    }
}
