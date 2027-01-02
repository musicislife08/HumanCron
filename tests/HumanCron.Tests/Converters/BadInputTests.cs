using HumanCron.Converters.Unix;
using HumanCron.Hangfire;
using HumanCron.Models;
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
        "on january 99",
        "every",
        "on",
        "every ,",
        "every , ,",
        "every \u0663 days",
        "every day at hours \u0669",
        "every fr\u0130day",
        "every wee\u212A",
        "every day\u200bat 2pm",
        "every day at 9am \ud83c",
        "every month on the 99999999999-3",
        "every month on the 1--3",
        "every month on the ,",
        "every day in january--march",
        "every day in january-march-may",
        "every month on 99999999999th friday",
        "every month on weekday nearest the 99999999999th"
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

    private static IEnumerable<TestCaseData> LongPhrases()
    {
        yield return new TestCaseData("every day" + new string(' ', 200_000) + "x").SetArgDisplayNames("spaces");
        yield return new TestCaseData("every " + new string('9', 200_000) + " days").SetArgDisplayNames("digits");
        yield return new TestCaseData("every " + string.Concat(Enumerable.Repeat("monday , ", 50_000)) + "x").SetArgDisplayNames("weekdays");
        yield return new TestCaseData("every day at hours " + string.Concat(Enumerable.Repeat("1 , ", 50_000)) + "x").SetArgDisplayNames("hours");
        yield return new TestCaseData("every month on the " + string.Concat(Enumerable.Repeat("1st and ", 50_000)) + "x").SetArgDisplayNames("days");
        yield return new TestCaseData("every day at 9am" + string.Concat(Enumerable.Repeat(" and 5pm", 50_000)) + "x").SetArgDisplayNames("times");
        yield return new TestCaseData("every day" + string.Concat(Enumerable.Repeat(" in january and", 50_000))).SetArgDisplayNames("months");
        yield return new TestCaseData(string.Concat(Enumerable.Repeat("every ", 50_000))).SetArgDisplayNames("every");
    }

    [TestCaseSource(nameof(LongPhrases))]
    public void VeryLongPhrase_IsRefusedQuickly(string phrase)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var result = UnixCronConverter.Create().ToCron(phrase);

        Assert.That(result, Is.TypeOf<ParseResult<string>.Error>());
        Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(5)));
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
        Assert.DoesNotThrow(() => HangfireCronConverter.Create().ToNaturalLanguage(expression), "Hangfire");
        Assert.DoesNotThrow(() => HangfireCronConverter.Create().ToNaturalLanguage(expression, DateTimeZone.Utc, DateTimeZoneProviders.Tzdb["Asia/Tokyo"]), "Hangfire");
    }
}
