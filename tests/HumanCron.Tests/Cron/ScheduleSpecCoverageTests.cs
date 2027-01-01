using HumanCron.Cron;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Quartz;
using HumanCron.Tests.Converters;
using NodaTime;
using NodaTime.Testing;
using Quartz;
using Quartz.Extensibility;
using IntervalUnit = HumanCron.Models.Internal.IntervalUnit;

namespace HumanCron.Tests.Cron;

/// <summary>
/// Every part of a schedule must change when it runs, or be refused. A new property without an entry here
/// fails, so that no target can silently drop it.
/// </summary>
[TestFixture]
public class ScheduleSpecCoverageTests
{
    private static readonly ScheduleSpec Daily = Spec(1, IntervalUnit.Days);
    private static readonly ScheduleSpec Monthly = Spec(1, IntervalUnit.Months);

    /// <summary>
    /// For each property, a schedule without it and the same schedule with it
    /// </summary>
    private static readonly Dictionary<string, ScheduleSpec[]> Specs = new()
    {
        [nameof(ScheduleSpec.Interval)] = [Spec(1, IntervalUnit.Hours), Spec(6, IntervalUnit.Hours)],
        [nameof(ScheduleSpec.Unit)] = [Spec(1, IntervalUnit.Hours), Spec(1, IntervalUnit.Minutes)],
        [nameof(ScheduleSpec.DayOfWeek)] = [Daily, Daily with { DayOfWeek = DayOfWeek.Monday }],
        [nameof(ScheduleSpec.DayPattern)] = [Daily, Daily with { DayPattern = DayPattern.Weekdays }],
        [nameof(ScheduleSpec.DayOfWeekList)] = [Daily, Daily with { DayOfWeekList = [DayOfWeek.Monday, DayOfWeek.Friday] }],
        [nameof(ScheduleSpec.DayOfWeekStart)] = Added(Daily with { DayOfWeekEnd = DayOfWeek.Thursday }, spec => spec with { DayOfWeekStart = DayOfWeek.Tuesday }),
        [nameof(ScheduleSpec.DayOfWeekEnd)] = [Daily, Daily with { DayOfWeekEnd = DayOfWeek.Thursday }],
        [nameof(ScheduleSpec.DayOfMonth)] = [Monthly, Monthly with { DayOfMonth = 15 }],
        [nameof(ScheduleSpec.Month)] = [Daily, Daily with { Month = new MonthSpecifier.Single(1) }],
        [nameof(ScheduleSpec.IsLastDay)] = [Monthly, Monthly with { IsLastDay = true }],
        [nameof(ScheduleSpec.IsLastDayOfWeek)] = Added(Daily with { DayOfWeek = DayOfWeek.Friday }, spec => spec with { IsLastDayOfWeek = true }),
        [nameof(ScheduleSpec.LastDayOffset)] = [Monthly, Monthly with { LastDayOffset = 2 }],
        [nameof(ScheduleSpec.IsNearestWeekday)] = Added(Monthly with { DayOfMonth = 15 }, spec => spec with { IsNearestWeekday = true }),
        [nameof(ScheduleSpec.NthOccurrence)] = Added(Daily with { DayOfWeek = DayOfWeek.Friday }, spec => spec with { NthOccurrence = 3 }),
        [nameof(ScheduleSpec.Second)] = [Daily, Daily with { Second = 30 }],
        [nameof(ScheduleSpec.SecondStart)] = Added(Daily with { SecondEnd = 30 }, spec => spec with { SecondStart = 0 }),
        [nameof(ScheduleSpec.SecondEnd)] = [Daily, Daily with { SecondEnd = 30 }],
        [nameof(ScheduleSpec.SecondStep)] = Added(Daily with { SecondStart = 0, SecondEnd = 30 }, spec => spec with { SecondStep = 5 }),
        [nameof(ScheduleSpec.SecondList)] = [Daily, Daily with { SecondList = [0, 30] }],
        [nameof(ScheduleSpec.MinuteStart)] = Added(Daily with { MinuteEnd = 30 }, spec => spec with { MinuteStart = 0 }),
        [nameof(ScheduleSpec.MinuteEnd)] = [Daily, Daily with { MinuteEnd = 30 }],
        [nameof(ScheduleSpec.MinuteStep)] = Added(Daily with { MinuteStart = 0, MinuteEnd = 30 }, spec => spec with { MinuteStep = 5 }),
        [nameof(ScheduleSpec.MinuteList)] = [Daily, Daily with { MinuteList = [0, 30] }],
        [nameof(ScheduleSpec.HourStart)] = Added(Daily with { HourEnd = 17 }, spec => spec with { HourStart = 9 }),
        [nameof(ScheduleSpec.HourEnd)] = [Daily, Daily with { HourEnd = 17 }],
        [nameof(ScheduleSpec.HourStep)] = Added(Daily with { HourStart = 9, HourEnd = 17 }, spec => spec with { HourStep = 2 }),
        [nameof(ScheduleSpec.EndsOnTheHour)] = Added(
            Spec(30, IntervalUnit.Minutes) with { HourStart = 9, HourEnd = 17 }, spec => spec with { EndsOnTheHour = true }),
        [nameof(ScheduleSpec.HourList)] = [Daily, Daily with { HourList = [9, 17] }],
        [nameof(ScheduleSpec.DayStart)] = Added(Daily with { DayEnd = 15 }, spec => spec with { DayStart = 1 }),
        [nameof(ScheduleSpec.DayEnd)] = [Daily, Daily with { DayEnd = 15 }],
        [nameof(ScheduleSpec.DayStep)] = Added(Daily with { DayStart = 1, DayEnd = 15 }, spec => spec with { DayStep = 3 }),
        [nameof(ScheduleSpec.DayList)] = [Monthly, Monthly with { DayList = [1, 15] }],
        [nameof(ScheduleSpec.TimeOfDay)] = [Daily, Daily with { TimeOfDay = new TimeOnly(14, 30) }],
        [nameof(ScheduleSpec.Year)] = [Daily, Daily with { Year = 2027 }]
    };

    private static IEnumerable<string> Properties() =>
        typeof(ScheduleSpec).GetProperties().Select(property => property.Name).Where(name => name != nameof(ScheduleSpec.TimeZone));

    [TestCaseSource(nameof(Properties))]
    public void Property_ChangesWhenItRunsOrIsRefused(string property)
    {
        Assert.That(Specs, Does.ContainKey(property), $"{property} has no test spec. Check that the compiler uses it.");
        var without = Specs[property][0];
        var with = Specs[property][1];

        Assert.That(ChangedProperties(without, with), Is.EqualTo(new[] { property }), "The two specs must differ in this property only");
        if (CronScheduleCompiler.Compile(with) is ParseResult<CronSchedule>.Success(var schedule) &&
            CronScheduleCompiler.Compile(without) is ParseResult<CronSchedule>.Success(var other))
        {
            Assert.That(schedule.HasSameFireTimes(other), Is.False, $"{property} was dropped");
        }
    }

    /// <summary>
    /// The same for Quartz, whose other two kinds of schedules do not go through cron. Every pair also runs with
    /// intervals that cron cannot count.
    /// </summary>
    [TestCaseSource(nameof(Properties))]
    public void Property_ChangesWhenQuartzRunsItOrIsRefused(string property)
    {
        Assert.That(Specs, Does.ContainKey(property), $"{property} has no test spec. Check that Quartz uses it.");
        ScheduleSpec[] intervals =
        [
            Spec(2, IntervalUnit.Days), Spec(2, IntervalUnit.Weeks), Spec(5, IntervalUnit.Months), Spec(2, IntervalUnit.Years),
            Spec(45, IntervalUnit.Seconds), Spec(45, IntervalUnit.Minutes), Spec(5, IntervalUnit.Hours)
        ];
        var pairs = property switch
        {
            nameof(ScheduleSpec.Interval) => intervals.Select(spec => new[] { spec, spec with { Interval = spec.Interval + 2 } }),
            nameof(ScheduleSpec.Unit) => intervals.Zip(intervals.Skip(1), (first, second) => new[] { first, second }),
            // The closing hour only matters when something runs later in that hour
            nameof(ScheduleSpec.EndsOnTheHour) => intervals.Select(interval => Specs[property]
                .Select(spec => spec with { Interval = interval.Interval, Unit = interval.Unit, MinuteList = [0, 30] }).ToArray()),
            _ => intervals.Select(interval => Specs[property].Select(spec => spec with { Interval = interval.Interval, Unit = interval.Unit }).ToArray())
        };

        foreach (var pair in pairs.Prepend(Specs[property]))
        {
            if (QuartzRuns(pair[0]) is { } without && QuartzRuns(pair[1]) is { } with)
            {
                Assert.That(with, Is.Not.EqualTo(without), $"{property} was dropped from {pair[1]}");
            }
        }
    }

    /// <summary>The first runs, or null when Quartz refuses</summary>
    private static List<Instant>? QuartzRuns(ScheduleSpec spec)
    {
        if (new QuartzScheduleBuilder(new FakeClock(QuartzConverting.Now)).Build(spec) is not ParseResult<QuartzSchedulePlan>.Success(var plan))
        {
            return null;
        }

        var trigger = TriggerBuilder.Create().WithSchedule(plan.Schedule).StartAt(plan.StartAt ?? QuartzConverting.Now.ToDateTimeOffset()).Build();
        return QuartzConverting.Runs((IOperableTrigger)trigger).Take(400).ToList();
    }

    [Test]
    public void Specs_HaveNoOtherProperties() => Assert.That(Specs.Keys, Is.EquivalentTo(Properties()));

    private static IEnumerable<string> ChangedProperties(ScheduleSpec first, ScheduleSpec second) =>
        typeof(ScheduleSpec).GetProperties()
            .Where(property => !Equals(property.GetValue(first), property.GetValue(second)))
            .Select(property => property.Name);

    private static ScheduleSpec[] Added(ScheduleSpec spec, Func<ScheduleSpec, ScheduleSpec> add) => [spec, add(spec)];

    private static ScheduleSpec Spec(int interval, IntervalUnit unit) =>
        new() { Interval = interval, Unit = unit, TimeZone = DateTimeZone.Utc };
}
