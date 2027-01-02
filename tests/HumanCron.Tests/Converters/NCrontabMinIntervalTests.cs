using HumanCron.Models;
using HumanCron.Parsing;

namespace HumanCron.Tests.Converters;

/// <summary>
/// Apps rely on MinInterval as a limit, so no wording and no mode may get around it
/// </summary>
[TestFixture]
public class NCrontabMinIntervalTests
{
    private static readonly string[][] TooOften =
    [
        ["every 5 minutes", "00:15:00", "15 minutes"],
        ["every 45 minutes between 0 and 59 of each hour", "00:30:00", "30 minutes"],
        ["every 59 minutes between minutes 0 and 59", "00:30:00", "30 minutes"],
        ["every 23 hours between hours 0 and 23", "02:00:00", "2 hours"],
        ["every 30 seconds", "00:01:00", "1 minute"],
        ["every second", "00:00:02", "2 seconds"],
        ["every month on 1st monday at hours 9,10", "02:00:00", "2 hours"],
        ["every day at hours 23,0", "02:00:00", "2 hours"],
    ];

    [Test]
    public void BelowTheFloor_IsRefusedInBothModes([ValueSource(nameof(TooOften))] string[] row, [Values] TranslationMode mode)
    {
        var result = NCrontabConverting.Convert(row[0], mode: mode, minInterval: TimeSpan.Parse(row[1]));

        Assert.That(result, Is.EqualTo(new ParseResult<string>.Error(
            $"'{row[0]}' runs more often than the minimum allowed interval of {row[2]}", ParseErrorReason.BelowMinInterval)));
    }

    // The language has no wording for a step through seconds. If it gets one, the floor must hold there too.
    [Test]
    public void StepThroughSeconds_NeverSucceedsBelowTheFloor([Values] TranslationMode mode) => Assert.That(
        NCrontabConverting.Convert("every 45 seconds between 0 and 59 of each minute", mode: mode, minInterval: TimeSpan.FromSeconds(30)),
        Is.TypeOf<ParseResult<string>.Error>());

    [TestCase("every 15 minutes", "00:15:00")]
    [TestCase("every 30 seconds", "00:00:30")]
    [TestCase("every day at 9am", "1.00:00:00")]
    public void AtTheFloor_IsAccepted(string phrase, string floor)
    {
        foreach (var mode in Enum.GetValues<TranslationMode>())
        {
            Assert.That(NCrontabConverting.Convert(phrase, mode: mode, minInterval: TimeSpan.Parse(floor)), Is.TypeOf<ParseResult<string>.Success>());
        }
    }

    [Test]
    public void Refusal_DoesNotSuggestSomethingBelowTheFloor()
    {
        // The step restarts each hour, so it would run at :45 and again at :00.
        Assert.That(((ParseResult<string>.Error)NCrontabConverting.Convert("every 45 minutes")).Message, Does.Contain("every 45 minutes between"));
        Assert.That(
            NCrontabConverting.Convert("every 45 minutes", minInterval: TimeSpan.FromMinutes(30)),
            Is.EqualTo(new ParseResult<string>.Error(
                "NCrontab cannot run something every 45 minutes, because it starts counting again each hour.", ParseErrorReason.NotSupportedByTarget)));
    }
}
