using HumanCron.Models;
using HumanCron.Parsing;
using HumanCron.Quartz;
using HumanCron.Tests.Engines;
using HumanCron.Tests.Parsing;
using HumanCron.Validation;
using NodaTime;
using Quartz;

namespace HumanCron.Tests.Validation;

/// <summary>
/// Compares the calculated gap with the times a real scheduler fires, so that a schedule never passes the
/// MinInterval floor and then runs more often. Uneven intervals without any other clause are left out,
/// because cron cannot run them and they are refused or run exactly.
/// </summary>
[TestFixture]
public class TightestGapEngineTests
{
    private static readonly int[] MinuteSteps = [1, 7, 20, 31, 40, 59];
    private static readonly int[] HourSteps = [1, 5, 11, 20, 23];

    private static IEnumerable<string> Phrases()
    {
        foreach (var step in MinuteSteps)
        {
            foreach (var range in new[] { "0 and 59", "0 and 30", "10 and 50", "45 and 15", "20 and 20" })
            {
                yield return $"every {step} minutes between minutes {range}";
                yield return $"every {step} minutes between {range} of each hour on monday";
            }

            foreach (var clause in new[] { "on monday", "in january", "at hours 9,12", "between hours 9 and 17", "between hours 22 and 6" })
            {
                yield return $"every {step} minutes {clause}";
            }
        }

        foreach (var step in HourSteps)
        {
            foreach (var range in new[] { "0 and 23", "9 and 17", "22 and 6", "8 and 8" })
            {
                yield return $"every {step} hours between hours {range}";
                yield return $"every {step} hours between {range} of each day in january";
            }

            yield return $"every {step} hours on weekdays";
            yield return $"every {step} hours on monday at minutes 0,50";
        }

        yield return "every 45 seconds on monday";
        yield return "every 2 days in january,february";
        yield return "every 3 days between the 1st and 31st";
        yield return "every day at hours 0,23";
        yield return "every hour at minutes 5,55";
        yield return "every day at 9am at minutes 0,30";
    }

    [TestCaseSource(nameof(Phrases))]
    public void CalculatedGap_IsNeverLongerThanTheRealGap(string phrase)
    {
        var options = new ScheduleParserOptions { TimeZone = DateTimeZone.Utc };
        var schedule = QuartzScheduleConverterFactory.Create().ToQuartzSchedule(phrase, options);
        Assert.That(schedule, Is.TypeOf<ParseResult<IScheduleBuilder>.Success>(), phrase);
        var trigger = ((ParseResult<IScheduleBuilder>.Success)schedule).Value.Build();
        Assert.That(trigger, Is.InstanceOf<ICronTrigger>());

        var fires = new QuartzEngine().Next(
            ((ICronTrigger)trigger).CronExpressionString!, DateTimeZone.Utc, Instant.FromUtc(2027, 1, 3, 0, 0), 300);
        var realGap = fires.Zip(fires.Skip(1), (first, second) => second.ToDateTimeUnspecified() - first.ToDateTimeUnspecified()).Min();

        Assert.That(TightestGapCalculator.Calculate(PhraseParsing.Accept(phrase)), Is.LessThanOrEqualTo(realGap));
    }
}
