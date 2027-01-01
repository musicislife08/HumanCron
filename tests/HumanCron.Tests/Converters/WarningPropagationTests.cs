using HumanCron.Converters.Unix;
using HumanCron.Formatting;
using HumanCron.Hangfire;
using HumanCron.Models;
using HumanCron.NCrontab.Converters;
using HumanCron.Parsing;
using HumanCron.Quartz.Converters;
using HumanCron.Tests.Parsing;
using NodaTime;

namespace HumanCron.Tests.Converters;

/// <summary>
/// A converter that unwraps a successful parse must keep its warnings.
/// </summary>
[TestFixture]
public class WarningPropagationTests
{
    private static readonly ScheduleParserOptions Options = new() { TimeZone = DateTimeZone.Utc };

    private static IReadOnlyList<ParseWarning> Warnings<T>(ParseResult<T> result)
    {
        Assert.That(result, Is.TypeOf<ParseResult<T>.Success>());
        return ((ParseResult<T>.Success)result).Warnings;
    }

    [Test]
    public void Unix_KeepsParserWarnings()
    {
        var converter = new UnixCronConverter(
            new WarningScheduleParser(), new NaturalLanguageFormatter(), SystemClock.Instance, DateTimeZone.Utc);

        Assert.That(Warnings(converter.ToCron("every day", Options)), Is.EqualTo(new[] { WarningScheduleParser.Warning }));
    }

    [Test]
    public void NCrontab_KeepsParserWarnings()
    {
        var converter = new NCrontabConverter(
            new WarningScheduleParser(), new NaturalLanguageFormatter(), SystemClock.Instance, DateTimeZone.Utc);

        Assert.That(Warnings(converter.ToNCrontab("every day", Options)), Is.EqualTo(new[] { WarningScheduleParser.Warning }));
    }

    [Test]
    public void Hangfire_KeepsParserWarnings()
    {
        var converter = new HangfireCronConverter(new WarningScheduleParser());

        Assert.That(Warnings(converter.ToHangfireCron("every day", Options)), Is.EqualTo(new[] { WarningScheduleParser.Warning }));
    }

    [TestCase("every day")]
    [TestCase("every month on 15")]
    public void Quartz_KeepsParserWarningsOnce(string phrase)
    {
        var converter = new QuartzScheduleConverter(
            new WarningScheduleParser(), new NaturalLanguageFormatter(), SystemClock.Instance, DateTimeZone.Utc);
        var expected = new[] { WarningScheduleParser.Warning };

        Assert.Multiple(() =>
        {
            Assert.That(Warnings(converter.ToQuartzSchedule(phrase, Options)), Is.EqualTo(expected));
            Assert.That(Warnings(converter.CalculateStartTime(phrase, Options)), Is.EqualTo(expected));
            Assert.That(Warnings(converter.CreateTriggerBuilder(phrase, Options)), Is.EqualTo(expected));
        });
    }
}
