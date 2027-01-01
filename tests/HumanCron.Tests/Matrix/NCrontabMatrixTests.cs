using HumanCron.Models;
using HumanCron.Tests.Converters;
using HumanCron.Tests.Cron;
using HumanCron.Tests.Engines;
using NodaTime;
using System.Text.RegularExpressions;

namespace HumanCron.Tests.Matrix;

/// <summary>
/// Every phrase of the matrix as NCrontab: the exact text, or a refusal. Accepted text runs through NCrontab and
/// through Hangfire's parser. NCrontab reads some invalid text with the wrong meaning instead of rejecting it, and
/// Hangfire does not, so the two must agree with each other and with the compiled model.
/// </summary>
[TestFixture]
public partial class NCrontabMatrixTests
{
    /// <summary>NCrontab runs when the date and the weekday both match, so a week of dates picks one weekday</summary>
    private static readonly string[][] NthWeekdays =
    [
        ["every month on 1st monday at 9am", "0 0 9 1-7 * 1"],
        ["every month on 2nd monday at 9am", "0 0 9 8-14 * 1"],
        ["every month on 3rd friday at 9am", "0 0 9 15-21 * 5"],
        ["every month on 4th monday at 9am", "0 0 9 22-28 * 1"],
        ["every month on 5th monday at 9am", "0 0 9 29-31 * 1"],
        ["every month on 1st sunday at 9am", "0 0 9 1-7 * 0"],
        ["every 2 months on 3rd friday at 9am", "0 0 9 15-21 */2 5"],
    ];

    private static IEnumerable<string[]> AcceptedRows() =>
        PhraseRows.Documented.Select(row => new[] { row[0], $"0 {row[1]}" })
            .Concat(PhraseRows.Seconds.Select(row => new[] { row[0], row[1] }))
            .Concat(NthWeekdays);

    private static IEnumerable<TestCaseData> ExactRows() => AcceptedRows().Select(row => new TestCaseData(row[0], row[1]));

    private static IEnumerable<string> RefusedPhrases() =>
        PhraseRows.QuartzAndHangfireOnly.Select(row => row[0]).Where(phrase => !phrase.Contains("3rd friday"))
            .Concat(PhraseRows.QuartzOnly.Concat(PhraseRows.CalendarIntervals).Select(row => row[0]))
            .Concat(["every 45 seconds", "every 45 minutes", "every month on last monday at 9am"]);

    private static IEnumerable<string> NotUnderstoodPhrases() => PhraseRows.NotUnderstood.Select(row => row[0]);

    private static IEnumerable<TestCaseData> EngineRows() =>
        from row in AcceptedRows()
        from zone in new[] { "America/New_York", "America/Phoenix" }
        select new TestCaseData(row[0], zone);

    [TestCaseSource(nameof(ExactRows))]
    public void Accepted_IsExact(string phrase, string cron) =>
        Assert.That(NCrontabConverting.Accept(phrase).Value, Is.EqualTo(cron));

    [Test]
    public void WhatNCrontabLacks_IsRefused([ValueSource(nameof(RefusedPhrases))] string phrase) =>
        Assert.That(NCrontabConverting.Refuse(phrase), Does.Contain("NCrontab"));

    [TestCaseSource(typeof(PhraseRows), nameof(PhraseRows.ExactOrRefused))]
    public void Undocumented_IsExactOrRefused(string phrase, string cron, string _)
    {
        if (NCrontabConverting.Convert(phrase) is ParseResult<string>.Success success)
        {
            Assert.That(success.Value, Is.EqualTo($"0 {cron}"));
        }
    }

    [Test]
    public void TextThatIsNotAPhrase_IsNotUnderstood([ValueSource(nameof(NotUnderstoodPhrases))] string phrase) =>
        NCrontabConverting.Refuse(phrase, reason: ParseErrorReason.NotUnderstood);

    [Test]
    public void PhrasesNoTargetCanRun_AreRefused()
    {
        foreach (var row in PhraseRows.NotSupportedByTarget)
        {
            Assert.That(NCrontabConverting.Refuse(row[0]), Does.Contain(row[1]));
        }
    }

    [TestCaseSource(typeof(PhraseRows), nameof(PhraseRows.PhoenixUserOnUtcServer))]
    public void PhoenixUserOnUtcServer_MovesTheDayWithTheHour(string phrase, string cron)
    {
        var user = DateTimeZoneProviders.Tzdb["America/Phoenix"];
        var result = NCrontabConverting.Accept(phrase, user.Id);

        Assert.That(result.Value, Is.EqualTo($"0 {cron}"));
        Assert.That(result.Warnings, Is.Empty);
        Assert.That(
            RunInBothEngines(result.Value, DateTimeZone.Utc, 6).Select(time => time.InUtc().WithZone(user).LocalDateTime),
            Is.EqualTo(ModelFireTimes.Next(Compiling.Accept(phrase), NCrontabConverting.Now.InZone(user).LocalDateTime, 6)));
    }

    [Test]
    public void NewYorkUserOnUtcServer_IsWarnedAboutTheClockChange()
    {
        var result = NCrontabConverting.Accept("every day at 9am", "America/New_York");

        Assert.That(result.Value, Is.EqualTo("0 0 14 * * *"));
        Assert.That(result.Warnings, Has.Count.EqualTo(1));
        Assert.That(result.Warnings[0].Kind, Is.EqualTo(ParseWarningKind.ClockChange));
        Assert.That(result.Warnings[0].Message, Does.Contain("March 14").And.Contain("10am"));
    }

    [Test]
    public void NthWeekdayThatCrossesMidnight_MovesUnlessItCanLeaveTheMonth()
    {
        Assert.That(NCrontabConverting.Accept("every month on 1st monday at 11pm", "America/Phoenix").Value, Is.EqualTo("0 0 6 2-8 * 2"));
        Assert.That(NCrontabConverting.Accept("every month on 2nd monday at 8pm", "America/Phoenix").Value, Is.EqualTo("0 0 3 9-15 * 2"));
        Assert.That(NCrontabConverting.Accept("every month on 2nd monday at 1am", "Asia/Kolkata").Value, Is.EqualTo("0 30 19 7-13 * 0"));
        Assert.That(
            NCrontabConverting.Refuse("every month on 4th monday at 11pm", "America/Phoenix"),
            Is.EqualTo(
                "11pm in America/Phoenix is 6am the next day on the server (UTC), and NCrontab cannot move these days to the next day. " +
                "Use only times before 5pm, which are on the same day in both places."));
        Assert.That(NCrontabConverting.Accept("every month on 1st monday at 4pm", "America/Phoenix").Value, Is.EqualTo("0 0 23 1-7 * 1"));
    }

    [Test]
    public void FifthMonday_SkipsMonthsWithoutOne()
    {
        var result = NCrontabConverting.Accept("every month on 5th monday at 9am");

        Assert.That(result.Warnings.Select(warning => warning.Kind), Is.EqualTo(new[] { ParseWarningKind.SkipsDates }));
        Assert.That(RunInBothEngines(result.Value, DateTimeZone.Utc, 5), Is.EqualTo(new[]
        {
            new LocalDateTime(2027, 3, 29, 9, 0), new LocalDateTime(2027, 5, 31, 9, 0), new LocalDateTime(2027, 8, 30, 9, 0),
            new LocalDateTime(2027, 11, 29, 9, 0), new LocalDateTime(2028, 1, 31, 9, 0),
        }));
    }

    [Test]
    public void FifthMondayInFebruary_RunsOnlyInLeapYearsThatHaveOne()
    {
        var cron = NCrontabConverting.Accept("every month on 5th monday in february at 9am").Value;

        Assert.That(cron, Is.EqualTo("0 0 9 29-31 2 1"));
        Assert.That(
            RunInBothEngines(cron, DateTimeZone.Utc, 2),
            Is.EqualTo(new[] { new LocalDateTime(2044, 2, 29, 9, 0), new LocalDateTime(2072, 2, 29, 9, 0) }));
    }

    [TestCaseSource(nameof(EngineRows))]
    [ByHand]
    public void Accepted_RunsWhenThePhraseSays(string phrase, string zoneId)
    {
        var zone = DateTimeZoneProviders.Tzdb[zoneId];
        var cron = NCrontabConverting.Accept(phrase, zoneId, zoneId).Value;

        Assert.That(cron.Split(' '), Has.Length.EqualTo(6));
        Assert.That(
            RunInBothEngines(cron, zone, 6),
            Is.EqualTo(ModelFireTimes.Next(Compiling.Accept(phrase), NCrontabConverting.Now.InZone(zone).LocalDateTime, 6)));
    }

    [TestCaseSource(typeof(PhraseCombinations), nameof(PhraseCombinations.Intervals))]
    [ByHand]
    public void EveryAcceptedCombination_RunsWhenThePhraseSays(string interval)
    {
        HashSet<string> seen = [];
        foreach (var phrase in PhraseCombinations.StartingWith(interval))
        {
            if (NCrontabConverting.Convert(phrase) is not ParseResult<string>.Success(var cron) || !seen.Add(cron))
            {
                continue;
            }

            AssertNoTextThatNCrontabMisreads(cron, phrase);
            Assert.That(
                RunInBothEngines(cron, DateTimeZone.Utc, 4),
                Is.EqualTo(ModelFireTimes.Next(Compiling.Accept(phrase), NCrontabConverting.Now.InUtc().LocalDateTime, 4)),
                $"'{phrase}' became '{cron}'");
        }
    }

    /// <summary>
    /// NCrontab accepts "5-1" and a step that is larger than its field, but runs them at the wrong times
    /// </summary>
    private static void AssertNoTextThatNCrontabMisreads(string cron, string phrase)
    {
        foreach (Match range in Range().Matches(cron))
        {
            Assert.That(int.Parse(range.Groups["first"].Value), Is.LessThan(int.Parse(range.Groups["last"].Value)), $"'{phrase}' became '{cron}'");
        }

        int[] sizes = [60, 60, 24, 31, 12, 7];
        foreach (var (field, size) in cron.Split(' ').Zip(sizes))
        {
            foreach (Match step in StepSize().Matches(field))
            {
                Assert.That(int.Parse(step.Groups["step"].Value), Is.LessThan(size), $"'{phrase}' became '{cron}'");
            }
        }
    }

    private static IReadOnlyList<LocalDateTime> RunInBothEngines(string cron, DateTimeZone zone, int count)
    {
        var times = new NCrontabEngine().Next(cron, zone, NCrontabConverting.Now, count);

        Assert.That(times, Is.EqualTo(new HangfireEngine().Next(cron, zone, NCrontabConverting.Now, count)), $"NCrontab and Hangfire disagree on '{cron}'");
        return times;
    }

    [GeneratedRegex("(?<first>[0-9]+)-(?<last>[0-9]+)")]
    private static partial Regex Range();

    [GeneratedRegex("/(?<step>[0-9]+)")]
    private static partial Regex StepSize();
}
