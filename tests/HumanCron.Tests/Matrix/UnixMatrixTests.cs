using HumanCron.Models;
using HumanCron.Tests.Converters;
using HumanCron.Tests.Cron;
using HumanCron.Tests.Engines;
using NodaTime;

namespace HumanCron.Tests.Matrix;

/// <summary>
/// Every phrase of the matrix as Unix cron: the exact text, or a refusal. No Unix engine exists for .NET, so
/// accepted text runs through Hangfire's 5-field parser, which reads this syntax the same way.
/// </summary>
[TestFixture]
public class UnixMatrixTests
{
    private static IEnumerable<TestCaseData> ExactRows() =>
        PhraseRows.Documented.Select(row => new TestCaseData(row[0], row[1]));

    private static IEnumerable<string> RefusedPhrases() =>
        PhraseRows.QuartzAndHangfireOnly.Concat(PhraseRows.QuartzOnly).Concat(PhraseRows.Seconds).Concat(PhraseRows.CalendarIntervals)
            .Select(row => row[0]);

    private static IEnumerable<string> NotUnderstoodPhrases() => PhraseRows.NotUnderstood.Select(row => row[0]);

    private static IEnumerable<TestCaseData> EngineRows() =>
        from row in PhraseRows.Documented
        from zone in new[] { "America/New_York", "America/Phoenix" }
        select new TestCaseData(row[0], zone);

    [TestCaseSource(nameof(ExactRows))]
    public void Documented_IsExact(string phrase, string cron) =>
        Assert.That(UnixConverting.Accept(phrase).Value, Is.EqualTo(cron));

    [Test]
    public void WhatUnixLacks_IsRefused([ValueSource(nameof(RefusedPhrases))] string phrase) => UnixConverting.Refuse(phrase);

    [TestCaseSource(typeof(PhraseRows), nameof(PhraseRows.ExactOrRefused))]
    public void Undocumented_IsExactOrRefused(string phrase, string cron, string _)
    {
        if (UnixConverting.Convert(phrase) is ParseResult<string>.Success success)
        {
            Assert.That(success.Value, Is.EqualTo(cron));
        }
    }

    [TestCaseSource(typeof(PhraseRows), nameof(PhraseRows.PhoenixUserOnUtcServer))]
    public void PhoenixUserOnUtcServer_MovesTheDayWithTheHour(string phrase, string cron)
    {
        var result = UnixConverting.Accept(phrase, "America/Phoenix");

        Assert.That(result.Value, Is.EqualTo(cron));
        Assert.That(result.Warnings, Is.Empty);
    }

    /// <summary>
    /// Winnipeg stopped changing its clocks in November 2026 and stays at UTC-5. NodaTime knows that since 3.3.5, and
    /// older versions would run this an hour late in winter.
    /// </summary>
    [Test]
    public void WinnipegUserOnUtcServer_HasOneTimeAllYear()
    {
        var result = UnixConverting.Accept("every day at 9am", "America/Winnipeg");

        Assert.That(result.Value, Is.EqualTo("0 14 * * *"));
        Assert.That(result.Warnings, Is.Empty);
    }

    [Test]
    public void TextThatIsNotAPhrase_IsNotUnderstood([ValueSource(nameof(NotUnderstoodPhrases))] string phrase) =>
        UnixConverting.Refuse(phrase, reason: ParseErrorReason.NotUnderstood);

    [Test]
    public void PhrasesNoTargetCanRun_AreRefused()
    {
        foreach (var row in PhraseRows.NotSupportedByTarget)
        {
            Assert.That(UnixConverting.Refuse(row[0]), Does.Contain(row[1]));
        }
    }

    [TestCaseSource(nameof(EngineRows))]
    [ByHand]
    public void Documented_RunsWhenThePhraseSays(string phrase, string zoneId)
    {
        var zone = DateTimeZoneProviders.Tzdb[zoneId];
        var cron = UnixConverting.Accept(phrase, zoneId, zoneId).Value;

        Assert.That(cron.Split(' '), Has.Length.EqualTo(5));
        Assert.That(
            new HangfireEngine().Next(cron, zone, UnixConverting.Now, 6),
            Is.EqualTo(ModelFireTimes.Next(Compiling.Accept(phrase), UnixConverting.Now.InZone(zone).LocalDateTime, 6)));
    }
}
