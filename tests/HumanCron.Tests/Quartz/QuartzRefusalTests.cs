using HumanCron.Models;
using HumanCron.Parsing;
using HumanCron.Quartz;
using NodaTime;
using Quartz;

namespace HumanCron.Tests.Quartz;

/// <summary>
/// A refusal names the part of the schedule that failed.
/// </summary>
[TestFixture]
public class QuartzRefusalTests
{
    [TestCase("every 45 minutes on weekdays", "weekdays")]
    [TestCase("every 10 days on weekends", "weekends")]
    [TestCase("every day in year 1900", "year 1900")]
    [TestCase("every 90 minutes on monday", "every 90 minutes")]
    public void Message_NamesWhatFailed(string phrase, string part)
    {
        var result = QuartzScheduleConverterFactory.Create()
            .ToQuartzSchedule(phrase, new ScheduleParserOptions { TimeZone = DateTimeZone.Utc });

        Assert.That(result, Is.TypeOf<ParseResult<IScheduleBuilder>.Error>());
        var error = (ParseResult<IScheduleBuilder>.Error)result;
        Assert.That(error.Reason, Is.EqualTo(ParseErrorReason.NotSupportedByTarget));
        Assert.That(error.Message, Does.Contain(part));
    }
}
