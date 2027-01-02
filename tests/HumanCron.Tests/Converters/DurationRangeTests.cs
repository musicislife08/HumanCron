using HumanCron.Converters.Duration;
using HumanCron.Models;
using HumanCron.Quartz;
using NodaTime;

namespace HumanCron.Tests.Converters;

/// <summary>
/// Durations and dates too large for the result type come back as errors, never as exceptions.
/// </summary>
[TestFixture]
public class DurationRangeTests
{
    private static readonly DateTimeOffset Anchor = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeZone Tokyo = DateTimeZoneProviders.Tzdb["Asia/Tokyo"];
    private static readonly DateTimeZone NewYork = DateTimeZoneProviders.Tzdb["America/New_York"];
    private readonly HumanDurationConverter _converter = HumanDurationConverter.Create();

    private static void AssertNotSupported<T>(ParseResult<T> result)
    {
        Assert.That(result, Is.TypeOf<ParseResult<T>.Error>());
        Assert.That(((ParseResult<T>.Error)result).Reason, Is.EqualTo(ParseErrorReason.NotSupportedByTarget));
    }

    [TestCase("99999999 days")]
    [TestCase("-99999999 days")]
    [TestCase("2147483647 weeks")]
    [TestCase("9223372036854775807 hours")]
    [TestCase("9999999999999999 seconds")]
    public void ParseDuration_OutsideTimeSpan_IsAnError(string duration)
    {
        AssertNotSupported(_converter.ParseDuration(duration));
    }

    // Longer than NodaTime's Period.ToDuration can handle, but well inside TimeSpan and the calendar
    [TestCase("110000 days", 110000)]
    [TestCase("3000000 hours", 125000)]
    public void LongDurationInsideTheRange_Works(string duration, int days)
    {
        var parsed = _converter.ParseDuration(duration);
        var future = _converter.ToFutureTime(duration, Anchor);

        Assert.Multiple(() =>
        {
            Assert.That(parsed, Is.EqualTo(new ParseResult<TimeSpan>.Success(TimeSpan.FromDays(days))));
            Assert.That(((ParseResult<DateTimeOffset>.Success)future).Value, Is.EqualTo(Anchor.AddDays(days)));
        });
    }

    [TestCase("99999999 days")]
    [TestCase("100000 years")]
    [TestCase("-100000 years")]
    [TestCase("-3000 years")]
    [TestCase("2147483647 months")]
    public void ToFutureTime_OutsideTheCalendar_IsAnError(string duration)
    {
        Assert.Multiple(() =>
        {
            AssertNotSupported(_converter.ToFutureTime(duration, Anchor));
            AssertNotSupported(_converter.ToFutureTime(duration, Anchor, NewYork));
            AssertNotSupported(QuartzScheduleConverterFactory.Create().CreateOneTimeTriggerBuilder(duration, Anchor));
        });
    }

    [Test]
    public void AnchorAtTheEdgeOfTheCalendar_IsAnError()
    {
        Assert.Multiple(() =>
        {
            AssertNotSupported(_converter.ToFutureTime("1 day", DateTimeOffset.MaxValue, Tokyo));
            AssertNotSupported(_converter.ToFutureTime("0 days", DateTimeOffset.MinValue, NewYork));
            AssertNotSupported(_converter.ToNaturalDuration(DateTimeOffset.MaxValue, Anchor, Tokyo));
            AssertNotSupported(_converter.ToNaturalDuration(Anchor, DateTimeOffset.MaxValue, Tokyo));
        });
    }
}
