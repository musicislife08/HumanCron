using HumanCron.Models;
using HumanCron.Parsing;

namespace HumanCron.Tests.Matrix;

/// <summary>
/// "every hour at 9am" runs 24 times a day with and without "at 9am". Whoever writes it means something else, so the time must not disappear silently.
/// </summary>
[TestFixture]
public class TimeWithoutEffectTests
{
    [TestCase("every hour at 9am", "\"every hour\" already includes 9am, so \"at 9am\" would change nothing. To run only then, use \"every day at 9am\".")]
    [TestCase("every 60 minutes at noon", "\"every 60 minutes\" already includes 12pm, so \"at 12pm\" would change nothing. To run only then, use \"every day at 12pm\".")]
    [TestCase("every minute at 9am",
        "\"every minute\" already includes 9am, so \"at 9am\" would change nothing. To run only then, use \"every day at 9am\" or \"every minute at hours 9\".")]
    [TestCase("every minute at 9:10am", "\"every minute\" already includes 9:10am, so \"at 9:10am\" would change nothing. To run only then, use \"every day at 9:10am\".")]
    [TestCase("every hour at 9am on monday in january",
        "\"every hour\" already includes 9am, so \"at 9am\" would change nothing. To run only then, use \"every day on monday in january at 9am\".")]
    [TestCase("every hour on january 1st at 9am",
        "\"every hour\" already includes 9am, so \"at 9am\" would change nothing. To run only then, use \"every day on january 1st at 9am\".")]
    [TestCase("every minute at 9am on weekdays",
        "\"every minute\" already includes 9am, so \"at 9am\" would change nothing. To run only then, use \"every day on weekdays at 9am\" or " +
        "\"every minute at hours 9 on weekdays\".")]
    public void Strict_Refuses(string phrase, string message)
    {
        foreach (var scheduler in EveryScheduler.Names)
        {
            Assert.That(EveryScheduler.Refuse(phrase, scheduler), Is.EqualTo(message), scheduler);
        }
    }

    [TestCase("every second at 9am", "every day at 9am\" or \"every second at hours 9")]
    [TestCase("every 60 seconds at 9am", "every day at 9am\" or \"every minute at hours 9")]
    public void Seconds_AreRefusedToo(string phrase, string suggestions)
    {
        foreach (var scheduler in EveryScheduler.Names.Skip(1))
        {
            Assert.That(EveryScheduler.Refuse(phrase, scheduler), Does.Contain(suggestions), scheduler);
        }
    }

    [TestCase("every hour at 9am", "0 * * * *", "every hour", "9am")]
    [TestCase("every hour at 9am on monday", "0 * * * 1", "every hour", "9am")]
    [TestCase("every minute at 9:10am", "* * * * *", "every minute", "9:10am")]
    public void Relaxed_LeavesOutTheTimeAndSaysSo(string phrase, string cron, string interval, string time)
    {
        foreach (var scheduler in EveryScheduler.Names)
        {
            var result = EveryScheduler.Accept(phrase, scheduler, TranslationMode.Relaxed);

            Assert.That(
                result.Value.Replace('?', '*').Replace("MON", "1"),
                Is.EqualTo(scheduler is "NCrontab" or "Quartz" ? $"0 {cron}" : cron), scheduler);
            Assert.That(result.Warnings.Single().Kind, Is.EqualTo(ParseWarningKind.Adjusted));
            Assert.That(
                result.Warnings.Single().Message,
                Does.StartWith($"\"{interval}\" already includes {time}, so {scheduler} leaves out \"at {time}\". This runs {interval}"));
        }
    }

    // The time says at which minute, or where the count starts
    [TestCase("every hour at 9:30am", "30 * * * *")]
    [TestCase("every 60 minutes at 9:30am", "30 * * * *")]
    [TestCase("every 2 hours at 9am", "0 1,3,5,7,9,11,13,15,17,19,21,23 * * *")]
    [TestCase("every 30 minutes at 9am", "*/30 * * * *")]
    [TestCase("every 24 hours at 9am", "0 9 * * *")]
    public void TimeWithAnEffect_Stays(string phrase, string cron)
    {

        foreach (var mode in Enum.GetValues<TranslationMode>())
        {
            Assert.That(EveryScheduler.Accept(phrase, "Unix cron", mode).Value, Is.EqualTo(cron));
            Assert.That(EveryScheduler.Accept(phrase, "Unix cron", mode).Warnings, Is.Empty);
        }
    }
}
