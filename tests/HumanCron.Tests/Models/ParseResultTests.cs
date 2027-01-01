using HumanCron.Converters.Duration;
using HumanCron.Converters.Unix;
using HumanCron.Models;
using HumanCron.NCrontab.Converters;
using HumanCron.Parsing;
using HumanCron.Quartz;
using NodaTime;
using Quartz;

namespace HumanCron.Tests.Models;

/// <summary>
/// Tests for the reason on ParseResult&lt;T&gt;.Error and the warnings on ParseResult&lt;T&gt;.Success.
/// </summary>
[TestFixture]
public class ParseResultTests
{
    private static readonly ScheduleParserOptions Utc = new() { TimeZone = DateTimeZone.Utc };
    private static readonly ScheduleParserOptions Floor = Utc with { MinInterval = TimeSpan.FromMinutes(15) };

    private static ParseErrorReason Reason<T>(ParseResult<T> result)
    {
        Assert.That(result, Is.TypeOf<ParseResult<T>.Error>());
        return ((ParseResult<T>.Error)result).Reason;
    }

    [Test]
    public void Success_HasNoWarningsByDefault()
    {
        Assert.That(new ParseResult<string>.Success("value").Warnings, Is.Empty);
    }

    [Test]
    public void Options_ModeDefaultsToStrict()
    {
        Assert.That(new ScheduleParserOptions().Mode, Is.EqualTo(TranslationMode.Strict));
    }

    [Test]
    public void TextThatIsNotASchedule_IsNotUnderstood()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Reason(UnixCronConverter.Create().ToCron("banana", Utc)), Is.EqualTo(ParseErrorReason.NotUnderstood));
            Assert.That(Reason(NCrontabConverter.Create().ToNCrontab("banana", Utc)), Is.EqualTo(ParseErrorReason.NotUnderstood));
            Assert.That(Reason(QuartzScheduleConverterFactory.Create().ToQuartzSchedule("banana", Utc)), Is.EqualTo(ParseErrorReason.NotUnderstood));
            Assert.That(Reason(QuartzScheduleConverterFactory.Create().CreateTriggerBuilder("banana", Utc)), Is.EqualTo(ParseErrorReason.NotUnderstood));
        });
    }

    [Test]
    public void SecondsOnUnix_IsNotSupportedByTarget()
    {
        Assert.That(Reason(UnixCronConverter.Create().ToCron("every 30 seconds", Utc)), Is.EqualTo(ParseErrorReason.NotSupportedByTarget));
    }

    [Test]
    public void ScheduleUnderTheFloor_IsBelowMinInterval()
    {
        const string phrase = "every 5 minutes";

        Assert.Multiple(() =>
        {
            Assert.That(Reason(UnixCronConverter.Create().ToCron(phrase, Floor)), Is.EqualTo(ParseErrorReason.BelowMinInterval));
            Assert.That(Reason(NCrontabConverter.Create().ToNCrontab(phrase, Floor)), Is.EqualTo(ParseErrorReason.BelowMinInterval));
            Assert.That(Reason(QuartzScheduleConverterFactory.Create().ToQuartzSchedule(phrase, Floor)), Is.EqualTo(ParseErrorReason.BelowMinInterval));
            Assert.That(Reason(QuartzScheduleConverterFactory.Create().CreateTriggerBuilder(phrase, Floor)), Is.EqualTo(ParseErrorReason.BelowMinInterval));
        });
    }

    [Test]
    public void RangeStepUnderTheFloor_IsBelowMinInterval()
    {
        var result = UnixCronConverter.Create().ToCron("every 5 minutes between 0 and 30 of each hour", Floor);

        Assert.That(Reason(result), Is.EqualTo(ParseErrorReason.BelowMinInterval));
    }

    [TestCase("every 45 minutes on monday")]
    [TestCase("every day in year 1900")]
    public void ScheduleQuartzRefuses_IsNotSupportedByTarget(string phrase)
    {
        var result = QuartzScheduleConverterFactory.Create().ToQuartzSchedule(phrase, Utc);

        Assert.That(Reason(result), Is.EqualTo(ParseErrorReason.NotSupportedByTarget));
    }

    [Test]
    public void TimeZoneUnknownToTheSystem_IsNotSupportedByTarget()
    {
        var options = Utc with { TimeZone = DateTimeZone.ForOffset(Offset.FromHoursAndMinutes(5, 17)) };

        var result = QuartzScheduleConverterFactory.Create().ToQuartzSchedule("every day", options);

        Assert.That(Reason(result), Is.EqualTo(ParseErrorReason.NotSupportedByTarget));
    }

    [Test]
    public void InvalidCronText_IsNotUnderstood()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Reason(UnixCronConverter.Create().ToNaturalLanguage("banana")), Is.EqualTo(ParseErrorReason.NotUnderstood));
            Assert.That(Reason(UnixCronConverter.Create().ToNaturalLanguage("*/5/5 * * * *")), Is.EqualTo(ParseErrorReason.NotUnderstood));
            Assert.That(Reason(NCrontabConverter.Create().ToNaturalLanguage("banana")), Is.EqualTo(ParseErrorReason.NotUnderstood));
        });
    }

    [Test]
    public void IntervalThatCannotBeDetermined_IsNotSupportedByTarget()
    {
        // NCrontabParser has the same branch, but its interval detection never reaches it
        Assert.Multiple(() =>
        {
            Assert.That(Reason(UnixCronConverter.Create().ToNaturalLanguage("*/2000 * * * *")), Is.EqualTo(ParseErrorReason.NotSupportedByTarget));
            Assert.That(Reason(new QuartzCronParser().Parse("0 */0 * * * ?")), Is.EqualTo(ParseErrorReason.NotSupportedByTarget));
        });
    }

    [Test]
    public void TriggerTypeWithoutWording_IsNotSupportedByTarget()
    {
        var result = QuartzScheduleConverterFactory.Create().ToNaturalLanguage(SimpleScheduleBuilder.Create());

        Assert.That(Reason(result), Is.EqualTo(ParseErrorReason.NotSupportedByTarget));
    }

    [Test]
    public void Durations_ReportTheReason()
    {
        var converter = HumanDurationConverter.Create();

        Assert.Multiple(() =>
        {
            Assert.That(Reason(converter.ParseDuration("banana")), Is.EqualTo(ParseErrorReason.NotUnderstood));
            Assert.That(Reason(converter.ParseDuration("1 month")), Is.EqualTo(ParseErrorReason.NotSupportedByTarget));
            Assert.That(Reason(converter.ToFutureTime("banana")), Is.EqualTo(ParseErrorReason.NotUnderstood));
        });
    }
}
