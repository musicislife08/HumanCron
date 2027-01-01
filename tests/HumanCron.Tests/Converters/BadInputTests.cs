using HumanCron.Converters.Unix;
using HumanCron.NCrontab.Converters;
using HumanCron.Parsing;
using HumanCron.Quartz;
using NodaTime;

namespace HumanCron.Tests.Converters;

/// <summary>
/// Bad user input must come back as a result. No converter catches every exception, so anything
/// thrown here reaches the caller.
/// </summary>
[TestFixture]
public class BadInputTests
{
    private static readonly string[] Phrases =
    [
        "every day at \u0663pm",
        "every day at 3:\u0663\u0660",
        "every hour between minutes 99999999999 and 3",
        "every hour between hours 99999999999 and 3",
        "every hour between hours 9am and 99999999999pm",
        "every 99999999999 minutes between 0 and 30 of each hour",
        "every 5 minutes between 99999999999 and 30 of each hour",
        "every 5 minutes between 0 and 99999999999 of each hour",
        "every 5 hours between 99999999999am and 5pm of each day",
        "every 2000000000 hours between 1 and 5 of each day",
        "every day in year \u0662\u0660\u0662\u0667",
        "every 5 minutes between 0 and 30 of each hour in year \u0662\u0660\u0662\u0667",
        "every day in year 0000",
        "every day in year 9999",
        "every 90 minutes",
        "every 0 minutes between 0 and 30 of each hour",
        "every 5 minutes between 0 and 99 of each hour",
        "every hour at minutes 99",
        "every month on the 99th to last day",
        "every month on last day in january",
        "every 2 weeks on weekdays",
        "every 99999999999 days",
        "every month on the 99999999999th",
        "every month on 99999999999th to last day",
        "on january 99"
    ];

    private static readonly string[] Expressions =
    [
        "*/5/5 * * * *",
        "* */5/5 * * *",
        "0 0 */5/5 * *",
        "0 0 * */5/5 *",
        "0 0 * * */5/5",
        "*/99999999999 * * * *",
        "*/2000 * * * *",
        "0 0 1 13 *",
        "0 0 1 jan mon",
        "0 0 1 1-99 *",
        "a b c d e",
        "- - - - -",
        "/ / / / /",
        ", , , , ,"
    ];

    private static IEnumerable<TimeSpan?> Floors() => [null, TimeSpan.FromMinutes(15)];

    [TestCaseSource(nameof(Phrases))]
    public void Phrase_NeverThrows(string phrase)
    {
        foreach (var floor in Floors())
        {
            var options = new ScheduleParserOptions { TimeZone = DateTimeZone.Utc, MinInterval = floor };

            Assert.DoesNotThrow(() => UnixCronConverter.Create().ToCron(phrase, options), "Unix");
            Assert.DoesNotThrow(() => NCrontabConverter.Create().ToNCrontab(phrase, options), "NCrontab");
            Assert.DoesNotThrow(() => QuartzScheduleConverterFactory.Create().CreateTriggerBuilder(phrase, options), "Quartz");
        }
    }

    [Test]
    public void Quartz_UnknownTimeZone_DoesNotThrow()
    {
        var options = new ScheduleParserOptions
        {
            TimeZone = DateTimeZone.ForOffset(Offset.FromHoursAndMinutes(5, 17))
        };

        Assert.DoesNotThrow(() => QuartzScheduleConverterFactory.Create().CreateTriggerBuilder("every day", options));
    }

    [TestCaseSource(nameof(Expressions))]
    public void Expression_NeverThrows(string expression)
    {
        Assert.DoesNotThrow(() => UnixCronConverter.Create().ToNaturalLanguage(expression), "Unix");
        Assert.DoesNotThrow(() => NCrontabConverter.Create().ToNaturalLanguage($"0 {expression}"), "NCrontab");
    }
}
