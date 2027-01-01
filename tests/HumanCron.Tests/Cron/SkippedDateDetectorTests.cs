using HumanCron.Cron;
using HumanCron.Models;
using HumanCron.Tests.Engines;
using NodaTime;

namespace HumanCron.Tests.Cron;

[TestFixture]
public class SkippedDateDetectorTests
{
    [TestCase("every month on 31", "There is no 31st in February, April, June, September and November. Those runs are skipped.")]
    [TestCase("every month on the 15th and 30th", "There is no 30th in February. Those runs are skipped.")]
    [TestCase("every month on the 30th and 31st in february,march,april", "There is no 30th in February and no 31st in February and April. Those runs are skipped.")]
    [TestCase("every year on february 29", "There is no 29th in February, except in leap years. Those runs are skipped.")]
    [TestCase("every month on 29", "There is no 29th in February, except in leap years. Those runs are skipped.")]
    [TestCase("every month on 29 in year 2027", "There is no 29th in February. Those runs are skipped.")]
    [TestCase("every month on 29th to last day", "There is no 29th to last day in February, except in leap years. Those runs are skipped.")]
    [TestCase("every month on 5th monday", "Not every month has a 5th Monday. Months without one are skipped.")]
    [TestCase("every year on 5th monday in march", "March does not have a 5th Monday every year. Years without one are skipped.")]
    [TestCase("every month on weekday nearest the 31st", "There is no 31st in February, April, June, September and November. Those runs are skipped.")]
    public void Warns(string phrase, string message) =>
        Assert.That(SkippedDateDetector.Detect(Compiling.Accept(phrase), CronDialect.Hangfire), Is.EqualTo(new ParseWarning(ParseWarningKind.SkipsDates, message)));

    [Test]
    public void NearestWeekdayInQuartz_RunsOnTheLastWeekdayOfShorterMonths()
    {
        Assert.That(
            SkippedDateDetector.Detect(Compiling.Accept("every month on weekday nearest the 31st"), CronDialect.Quartz),
            Is.EqualTo(new ParseWarning(
                ParseWarningKind.SkipsDates,
                "There is no 31st in February, April, June, September and November. Those runs happen on the last weekday of the month instead.")));
        Assert.That(
            new QuartzEngine().Next("0 0 9 31W * ?", DateTimeZone.Utc, Instant.FromUtc(2027, 2, 1, 0, 0), 1),
            Is.EqualTo(new[] { new LocalDateTime(2027, 2, 26, 9, 0) }));
    }

    [TestCase("every month on 28")]
    [TestCase("every year on march 31")]
    [TestCase("every month on 31 in january,march")]
    [TestCase("every month on 29 in year 2028")]
    [TestCase("every month on 5th monday in march in year 2027")]
    [TestCase("every 2 days between the 1st and 31st of each month")]
    [TestCase("every month between the 1st and 31st")]
    [TestCase("every month between the 25th and 5th")]
    [TestCase("every month on last day")]
    [TestCase("every month on 4th monday")]
    [TestCase("every month on last monday")]
    [TestCase("every month on weekday nearest the 28th")]
    [TestCase("every day")]
    public void DoesNotWarn(string phrase) => Assert.That(SkippedDateDetector.Detect(Compiling.Accept(phrase), CronDialect.Hangfire), Is.Null);
}
