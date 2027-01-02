using HumanCron.Models;
using HumanCron.Parsing;
using Quartz;

namespace HumanCron.Tests.Converters;

/// <summary>
/// Apps rely on MinInterval as a limit, so no wording, no mode and no kind of Quartz trigger may get around it
/// </summary>
[TestFixture]
public class QuartzMinIntervalTests
{
    private static readonly string[][] TooOften =
    [
        ["every 5 minutes", "00:15:00", "15 minutes"],
        ["every 45 minutes between 0 and 59 of each hour", "00:30:00", "30 minutes"],
        ["every 59 minutes between minutes 0 and 59", "00:30:00", "30 minutes"],
        ["every 23 hours between hours 0 and 23", "02:00:00", "2 hours"],
        ["every 30 seconds", "00:01:00", "1 minute"],
        ["every month on weekday nearest the 15th at hours 9,10", "02:00:00", "2 hours"],
        ["every 2 days at hours 9,10", "02:00:00", "2 hours"],
        ["every 2 days at hours 0,23", "1.00:00:00", "1 day"],
        ["every 2 weeks at hours 9,17", "09:00:00", "9 hours"],
        ["every 2 weeks on monday,thursday", "4.00:00:00", "4 days"],
        ["every 2 weeks on weekdays", "2.00:00:00", "2 days"],
        ["every 5 months on the 1st and 15th", "15.00:00:00", "15 days"],
        ["every 5 months between the 1st and 5th", "2.00:00:00", "2 days"],
        ["every 2 years in april,may", "31.00:00:00", "31 days"],
        ["every 2 weeks", "15.00:00:00", "15 days"],
        ["every 45 minutes", "01:00:00", "1 hour"],
        ["every 45 minutes at 9am", "00:46:00", "46 minutes"],
        ["every 90 seconds", "00:02:00", "2 minutes"],
        ["every 36 hours", "2.00:00:00", "2 days"],
        // 4 years that include February 2100 are a day shorter than all others
        ["every 4 years", "1461.00:00:00", "1461 days"],
    ];

    [Test]
    public void BelowTheFloor_IsRefusedInBothModesByBothMethods([ValueSource(nameof(TooOften))] string[] row, [Values] TranslationMode mode)
    {
        var floor = TimeSpan.Parse(row[1]);
        var message = $"'{row[0]}' runs more often than the minimum allowed interval of {row[2]}";

        Assert.That(
            QuartzConverting.Convert(row[0], mode: mode, minInterval: floor),
            Is.EqualTo(new ParseResult<IScheduleBuilder>.Error(message, ParseErrorReason.BelowMinInterval)));
        Assert.That(
            QuartzConverting.ConvertToTrigger(row[0], mode: mode, minInterval: floor),
            Is.EqualTo(new ParseResult<TriggerBuilder<IJob>>.Error(message, ParseErrorReason.BelowMinInterval)));
    }

    [TestCase("every 15 minutes", "00:15:00")]
    [TestCase("every 45 minutes", "00:30:00")]
    [TestCase("every 45 minutes", "00:45:00")]
    [TestCase("every 5 hours at 9am", "05:00:00")]
    [TestCase("every week", "7.00:00:00")]
    [TestCase("every 2 days at 9am", "2.00:00:00")]
    [TestCase("every 2 weeks at hours 9,17", "08:00:00")]
    [TestCase("every 2 days at hours 0,23", "23:00:00")]
    [TestCase("every 2 weeks on monday,thursday", "3.00:00:00")]
    [TestCase("every 2 weeks on monday", "14.00:00:00")]
    [TestCase("every 2 weeks on monday in january", "14.00:00:00")]
    [TestCase("every 5 months on the 1st and 15th", "14.00:00:00")]
    [TestCase("every 5 months on the 15th", "150.00:00:00")]
    [TestCase("every 2 years on april 10", "730.00:00:00")]
    [TestCase("every 2 years on april 10 in year 2027", "730.00:00:00")]
    [TestCase("every 4 years", "1460.00:00:00")]
    public void AtTheFloor_IsAcceptedInBothModesByBothMethods(string phrase, string floor)
    {
        foreach (var mode in Enum.GetValues<TranslationMode>())
        {
            Assert.That(QuartzConverting.Convert(phrase, mode: mode, minInterval: TimeSpan.Parse(floor)), Is.TypeOf<ParseResult<IScheduleBuilder>.Success>());
            Assert.That(QuartzConverting.ConvertToTrigger(phrase, mode: mode, minInterval: TimeSpan.Parse(floor)), Is.TypeOf<ParseResult<TriggerBuilder<IJob>>.Success>());
        }
    }

    [Test]
    public void EveryWeekWithAFloorOfSevenDays_RunsWeekly()
    {
        Assert.That(QuartzConverting.Convert("every week", minInterval: TimeSpan.FromDays(7)), Is.TypeOf<ParseResult<IScheduleBuilder>.Success>());

        var runs = QuartzConverting.Runs(QuartzConverting.AcceptTrigger("every week")).Take(60).ToList();
        Assert.That(runs.Zip(runs.Skip(1), (first, second) => second - first), Is.All.EqualTo(NodaTime.Duration.FromDays(7)));
    }

    [Test]
    public void Refusal_DoesNotSuggestSomethingBelowTheFloor()
    {
        // The step restarts each hour, so it would run at :45 and again at :00.
        var floor = TimeSpan.FromMinutes(30);
        Assert.That(QuartzConverting.Refuse("every 45 minutes on monday"), Does.Contain("every 45 minutes between"));
        Assert.That(
            ((ParseResult<IScheduleBuilder>.Error)QuartzConverting.Convert("every 45 minutes on monday", minInterval: floor)).Message,
            Does.Not.Contain("every 45 minutes between"));
    }
}
