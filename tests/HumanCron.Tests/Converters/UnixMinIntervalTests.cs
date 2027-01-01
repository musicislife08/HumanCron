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
        ["every second", "1", "1 minute"],
        ["every day at hours 23,0", "120", "2 hours"],
    ];

    [Test]
    public void AtTheFloor_IsAccepted([Values] TranslationMode mode)
    {
        Assert.Multiple(() =>
        {
            Assert.That(UnixConverting.Convert("every 15 minutes", mode: mode, minInterval: TimeSpan.FromMinutes(15)), Is.TypeOf<ParseResult<string>.Success>());
            Assert.That(UnixConverting.Convert("every day at 9am", mode: mode, minInterval: TimeSpan.FromDays(1)), Is.TypeOf<ParseResult<string>.Success>());
        });
    }
}
