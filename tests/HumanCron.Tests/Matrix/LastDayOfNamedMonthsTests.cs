using HumanCron.Parsing;
using HumanCron.Tests.Converters;
using HumanCron.Tests.Cron;
using HumanCron.Tests.Engines;
using NodaTime;

namespace HumanCron.Tests.Matrix;

/// <summary>
/// June always ends on the 30th, so a scheduler without a last day can run it exactly
/// </summary>
[TestFixture]
public class LastDayOfNamedMonthsTests
{
    [TestCaseSource(typeof(PhraseRows), nameof(PhraseRows.LastDayOfNamedMonths))]
    public void MonthsOfOneLength_AreADate(string phrase, string unix, string quartz, string hangfire)
    {
        foreach (var mode in Enum.GetValues<TranslationMode>())
        {
            foreach (var (scheduler, cron) in EveryScheduler.Names.Zip([unix, $"0 {unix}", hangfire, quartz]))
            {
                Assert.That(EveryScheduler.Accept(phrase, scheduler, mode).Value, Is.EqualTo(cron), $"{scheduler}, {mode}");
                Assert.That(EveryScheduler.Accept(phrase, scheduler, mode).Warnings, Is.Empty, $"{scheduler}, {mode}");
            }
        }

        Assert.That(
            new HangfireEngine().Next(unix, DateTimeZone.Utc, UnixConverting.Now, 20),
            Is.EqualTo(ModelFireTimes.Next(Compiling.Accept(phrase), UnixConverting.Now.InUtc().LocalDateTime, 20)));
    }

    // The 1st at midnight in UTC
    [Test]
    public void Date_MovesBetweenZones() =>
        Assert.That(UnixConverting.Accept("every month on last day in june at 11pm", "America/Phoenix").Value, Is.EqualTo("0 6 1 7 *"));

    [TestCase("every month on last day")]
    [TestCase("every month on last day in february")]
    [TestCase("every month on last day in march,june,september,december")]
    [TestCase("every month on last weekday in june")]
    public void OtherLastDays_StayRefused(string phrase)
    {
        foreach (var scheduler in EveryScheduler.Names.Take(2))
        {
            Assert.That(EveryScheduler.Refuse(phrase, scheduler), Does.Contain("cannot run on the last "));
        }
    }
}
