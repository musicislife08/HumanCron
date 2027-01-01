using HumanCron.Models;
using HumanCron.Parsing;

namespace HumanCron.Tests.Converters;

/// <summary>
/// Apps rely on MinInterval as a limit, so no wording and no mode may get around it
/// </summary>
[TestFixture]
public class UnixMinIntervalTests
{
    [Test]
    public void BelowTheFloor_IsRefusedInBothModes([ValueSource(nameof(TooOften))] string[] row, [Values] TranslationMode mode)
    {
        var result = UnixConverting.Convert(row[0], mode: mode, minInterval: TimeSpan.FromMinutes(int.Parse(row[1])));

        Assert.That(result, Is.EqualTo(new ParseResult<string>.Error(
            $"'{row[0]}' runs more often than the minimum allowed interval of {row[2]}", ParseErrorReason.BelowMinInterval)));
    }

    private static readonly string[][] TooOften =
    [
        ["every 5 minutes", "15", "15 minutes"],
        ["every 45 minutes between 0 and 59 of each hour", "30", "30 minutes"],
        ["every 59 minutes between minutes 0 and 59", "30", "30 minutes"],
        ["every 23 hours between hours 0 and 23", "120", "2 hours"],
        ["every day at hours 23,0", "120", "2 hours"],
    ];

    /// <summary>
    /// In strict mode the phrase counts. In relaxed mode it runs every minute, and that counts.
    /// </summary>
    [TestCase("every second")]
    [TestCase("every 30 seconds")]
    public void SecondsInRelaxedMode_AreCheckedAsTheMinutesTheyBecome(string phrase)
    {
        Assert.That(
            UnixConverting.Convert(phrase, minInterval: TimeSpan.FromMinutes(1)),
            Is.EqualTo(new ParseResult<string>.Error($"'{phrase}' runs more often than the minimum allowed interval of 1 minute", ParseErrorReason.BelowMinInterval)));
        Assert.That(
            UnixConverting.Convert(phrase, mode: TranslationMode.Relaxed, minInterval: TimeSpan.FromMinutes(1)), Is.TypeOf<ParseResult<string>.Success>());
        Assert.That(
            (UnixConverting.Convert(phrase, mode: TranslationMode.Relaxed, minInterval: TimeSpan.FromSeconds(61)) as ParseResult<string>.Error)?.Reason,
            Is.EqualTo(ParseErrorReason.BelowMinInterval));
    }

    [Test]
    public void AtTheFloor_IsAccepted([Values] TranslationMode mode)
    {
        Assert.Multiple(() =>
        {
            Assert.That(UnixConverting.Convert("every 15 minutes", mode: mode, minInterval: TimeSpan.FromMinutes(15)), Is.TypeOf<ParseResult<string>.Success>());
            Assert.That(UnixConverting.Convert("every day at 9am", mode: mode, minInterval: TimeSpan.FromDays(1)), Is.TypeOf<ParseResult<string>.Success>());
        });
    }

    [Test]
    public void Refusal_DoesNotSuggestSomethingBelowTheFloor()
    {
        // The step restarts each hour, so it would run at :45 and again at :00.
        Assert.That(((ParseResult<string>.Error)UnixConverting.Convert("every 45 minutes")).Message, Does.Contain("every 45 minutes between"));
        Assert.That(
            UnixConverting.Convert("every 45 minutes", minInterval: TimeSpan.FromMinutes(30)),
            Is.EqualTo(new ParseResult<string>.Error(
                "Unix cron cannot run something every 45 minutes, because it starts counting again each hour.", ParseErrorReason.NotSupportedByTarget)));
    }
}
