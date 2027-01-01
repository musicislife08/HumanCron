using HumanCron.Cron;
using HumanCron.Cron.Days;
using HumanCron.Tests.Cron;
using HumanCron.Tests.Engines;
using HumanCron.Validation;
using NodaTime;

namespace HumanCron.Tests.Validation;

/// <summary>
/// The gap of a compiled schedule enforces MinInterval, so it must never be longer than the real gap
/// </summary>
[TestFixture]
public class CronScheduleGapTests
{
    [TestCase("every 45 minutes between 0 and 59 of each hour", "00:15:00")]
    [TestCase("every 59 minutes between minutes 0 and 59", "00:01:00")]
    [TestCase("every 23 hours between hours 0 and 23", "01:00:00")]
    [TestCase("every 3 hours at minutes 0", "03:00:00")]
    [TestCase("every 30 seconds", "00:00:30")]
    [TestCase("every 15 minutes", "00:15:00")]
    [TestCase("every hour at minutes 0,50", "00:10:00")]
    [TestCase("every 2 hours at minutes 0,50", "00:50:00")]
    [TestCase("every day at hours 0,23", "01:00:00")]
    [TestCase("every monday at hours 0,23", "23:00:00")]
    [TestCase("every day between hours 9 and 17", "01:00:00")]
    [TestCase("every day", "1.00:00:00")]
    [TestCase("every week", "7.00:00:00")]
    [TestCase("every monday,thursday", "3.00:00:00")]
    [TestCase("every 2 days between the 1st and 31st of each month", "1.00:00:00")]
    [TestCase("every month", "28.00:00:00")]
    [TestCase("every 3 months", "90.00:00:00")]
    [TestCase("every month on the 31st", "31.00:00:00")]
    [TestCase("every month on last day", "28.00:00:00")]
    [TestCase("every year", "365.00:00:00")]
    [TestCase("every year on february 29", "1461.00:00:00")]
    [TestCase("every day in year 2500", "1.00:00:00")]
    [TestCase("every day in year 1900", "1.00:00:00")]
    [TestCase("every day at hours 0,23 in year 2500", "01:00:00")]
    [TestCase("every month on weekday nearest the 31st in year 2500", "28.00:00:00")]
    public void Gap(string phrase, string expected) =>
        Assert.That(TightestGapCalculator.Calculate(Compiling.Accept(phrase)), Is.EqualTo(TimeSpan.Parse(expected)));

    [Test]
    public void SingleRun_HasNoGap() =>
        Assert.That(TightestGapCalculator.Calculate(Compiling.Accept("every year in year 2027")), Is.EqualTo(TimeSpan.MaxValue));

    /// <summary>
    /// Quartz runs the weekday nearest the 31st in every month, the model only in months with a 31st
    /// </summary>
    [Test]
    public void NearestWeekday_CountsTheRunsSomeSchedulersAdd() =>
        Assert.That(TightestGapCalculator.Calculate(Compiling.Accept("every month on weekday nearest the 31st")),
            Is.EqualTo(TightestGapCalculator.Calculate(Compiling.Accept("every month on last weekday"))));

    [Test]
    [ByHand]
    public void RandomSchedules_GapIsNeverLongerThanInQuartz()
    {
        const int schedules = 1500;
        var random = new Random(20270105);
        var exact = 0;
        var from = Instant.FromUtc(2026, 12, 31, 0, 0);

        for (var i = 0; i < schedules; i++)
        {
            var schedule = RandomSchedule(random);
            var cron = QuartzText.Write(schedule);
            var fires = new QuartzEngine().Next(cron, DateTimeZone.Utc, from, 400);
            if (fires.Count < 2)
            {
                continue;
            }

            var real = fires.Zip(fires.Skip(1), (first, second) => second.ToDateTimeUnspecified() - first.ToDateTimeUnspecified()).Min();
            var calculated = TightestGapCalculator.Calculate(schedule);
            Assert.That(calculated, Is.LessThanOrEqualTo(real), cron);
            exact += calculated == real ? 1 : 0;
        }

        // The rest have their smallest gap after the 400 runs that were compared.
        Assert.That(exact, Is.GreaterThan(schedules * 3 / 4));
    }

    private static CronSchedule RandomSchedule(Random random) => new(
        random.Next(3) > 0 ? new ValueList([random.Next(60)]) : RandomField(random, 0, 59),
        random.Next(3) > 0 ? new ValueList([random.Next(60)]) : RandomField(random, 0, 59),
        RandomField(random, 0, 23),
        random.Next(2) > 0 ? new AnyValue() : RandomField(random, 1, 12),
        random.Next(9) switch
        {
            0 or 1 => new DaysOfMonth(RandomField(random, 1, 31)),
            2 => new DaysOfWeek(RandomField(random, 0, 6).Values(0, 6).Select(day => (DayOfWeek)day).ToList()),
            3 => new LastDay(random.Next(31)),
            4 => new LastWeekday(),
            5 => new NearestWeekday(random.Next(1, 32)),
            6 => new NthWeekday((DayOfWeek)random.Next(7), random.Next(1, 6)),
            7 => new LastDayOfWeek((DayOfWeek)random.Next(7)),
            _ => new EveryDay()
        },
        random.Next(6) == 0 ? 2028 : null);

    private static CronField RandomField(Random random, int min, int max)
    {
        var start = random.Next(min, max + 1);
        return random.Next(4) switch
        {
            0 => new Step(start, null, random.Next(1, max + 1)),
            1 => new Step(start, random.Next(start, max + 1), random.Next(1, max + 1)),
            2 => new ValueList([start]),
            _ => new ValueList(Enumerable.Range(0, random.Next(2, 5)).Select(_ => random.Next(min, max + 1)).ToList())
        };
    }
}
