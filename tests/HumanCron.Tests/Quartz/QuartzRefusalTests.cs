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
    [TestCase("every 2 weeks on weekdays", "weekdays")]
    [TestCase("every 3 weeks on weekends", "weekends")]
    [TestCase("every day in year 1900", "Year")]
    [TestCase("every 90 minutes", "every 90 minutes")]
    public void Message_NamesWhatFailed(string phrase, string part)
    {
        var result = QuartzScheduleConverterFactory.Create()
            .ToQuartzSchedule(phrase, new ScheduleParserOptions { TimeZone = DateTimeZone.Utc });

        Assert.That(result, Is.TypeOf<ParseResult<IScheduleBuilder>.Error>());
        var error = (ParseResult<IScheduleBuilder>.Error)result;
        Assert.Multiple(() =>
        {
            Assert.That(error.Message, Does.Contain($"'{phrase}'").And.Contain(part));
            Assert.That(error.Exception, Is.Not.Null);
        });
    }
}
