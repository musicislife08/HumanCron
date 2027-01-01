using HumanCron.Cron;
using HumanCron.Cron.Days;
using HumanCron.Models;
using HumanCron.Tests.Engines;
using NodaTime;

namespace HumanCron.Tests.Cron;

/// <summary>
/// Random schedules between random zones: what the shifter accepts must run at the same instants as before, and a move to the
/// nearest times must run when it says, on the days of the schedule
/// </summary>
[TestFixture]
[ByHand]
public class ShiftedFireTimesTests
{
    private const int SchedulesPerWindow = 1500;

    private static readonly DateTimeZone[] Zones = new[]
    {
        "America/Phoenix", "America/New_York", "Europe/London", "Asia/Kolkata", "Asia/Kathmandu", "Pacific/Auckland", "UTC",
    }.Select(id => DateTimeZoneProviders.Tzdb[id]).ToArray();

    // No zone above changes its clocks in these periods. Together they have the end of months with 28, 29, 30 and 31 days.
    [TestCase("2027-01-05", "2027-03-12")]
    [TestCase("2028-01-05", "2028-03-10")]
    [TestCase("2027-04-06", "2027-09-24")]
    public void AcceptedSchedules_RunAtTheSameInstants(string first, string last)
    {
        var start = Instant.FromDateTimeOffset(DateTimeOffset.Parse($"{first}T12:00Z"));
        var end = Instant.FromDateTimeOffset(DateTimeOffset.Parse($"{last}T12:00Z"));
        var random = new Random(20270105);
        var movedDays = 0;
        var refused = 0;

        for (var i = 0; i < SchedulesPerWindow; i++)
        {
            var schedule = RandomSchedule(random);
            var zones = random.GetItems(Zones, 2);
            if (CronZoneShifter.Shift(schedule, zones[0], RunZone.OfServer(zones[1]), start, CronDialect.Unix) is not ParseResult<CronSchedule>.Success(var shifted))
            {
                refused++;
                CheckNearest(schedule, zones[0], zones[1], start, end);
                continue;
            }

            movedDays += shifted.Day == schedule.Day ? 0 : 1;
            var expected = Instants(schedule, zones[0], start, end);
            var description = $"{QuartzText.Write(schedule)} in {zones[0]} became {QuartzText.Write(shifted)} in {zones[1]}";
            Assert.That(Instants(shifted, zones[1], start, end), Is.EqualTo(expected), description);

            if (i % 10 == 0)
            {
                Assert.That(EngineInstants(shifted, zones[1], start, end), Is.EqualTo(expected.Take(5)), description);
            }
        }

        Assert.That(movedDays, Is.GreaterThan(SchedulesPerWindow / 20), "too few schedules changed their day");
        Assert.That(refused, Is.InRange(SchedulesPerWindow / 20, SchedulesPerWindow * 2 / 3));
    }

    private static void CheckNearest(CronSchedule schedule, DateTimeZone user, DateTimeZone server, Instant start, Instant end)
    {
        var moved = CronZoneShifter.ShiftToNearest(schedule, user, RunZone.OfServer(server), start, CronDialect.Unix);
        var description = $"{QuartzText.Write(schedule)} in {user} became {QuartzText.Write(moved.OnServer)} in {server}: {string.Join(' ', moved.Problems)}";
        var late = NodaTime.Duration.FromTimeSpan(moved.Late);

        // Runs around the ends of the period can be on the other side of it in only one of the lists
        var day = NodaTime.Duration.FromDays(2);
        var inside = Instants(moved.OnServer, server, start, end).Where(run => run > start + day && run < end - day).ToList();
        Assert.That(
            inside, Is.EqualTo(Instants(moved.ForUser, user, start, end).Select(run => run + late).Where(run => run > start + day && run < end - day)), description);
        Assert.That(moved.Problems, Is.Not.Empty, description);

        var asked = schedule.FireDates(start.InUtc().Year - 1, end.InUtc().Year + 1).ToHashSet();
        Assert.That(inside.Select(run => run.InZone(user).Date.ToDateOnly()).Distinct().Where(date => !asked.Contains(date)), Is.Empty, description);
    }

    private static List<Instant> Instants(CronSchedule schedule, DateTimeZone zone, Instant start, Instant end) =>
        (from date in schedule.FireDates(start.InUtc().Year - 1, end.InUtc().Year)
            from hour in schedule.Hours.Values(0, 23)
            from minute in schedule.Minutes.Values(0, 59)
            let instant = (LocalDate.FromDateOnly(date) + new LocalTime(hour, minute)).InZoneLeniently(zone).ToInstant()
            where instant > start && instant <= end
            select instant).ToList();

    /// <summary>The first runs of the Unix text, or fewer when the period has fewer</summary>
    private static IEnumerable<Instant> EngineInstants(CronSchedule schedule, DateTimeZone zone, Instant start, Instant end)
    {
        var cron = ((ParseResult<string>.Success)CronRenderer.Render(schedule, CronDialect.Unix)).Value;
        return new HangfireEngine().Next(cron, zone, start, 5).Select(time => time.InZoneLeniently(zone).ToInstant()).Where(instant => instant <= end);
    }

    private static CronSchedule RandomSchedule(Random random)
    {
        CronField minutes = random.Next(4) switch
        {
            0 => new Step(0, null, random.GetItems([10, 15, 20, 30], 1)[0]),
            1 => new Step(random.Next(0, 20), random.Next(20, 60), random.Next(5, 20)),
            _ => new ValueList([random.Next(60)])
        };
        CronField hours = random.Next(5) switch
        {
            0 => new AnyValue(),
            1 => new Step(0, null, random.GetItems([2, 3, 6, 12], 1)[0]),
            2 => new Step(random.Next(0, 12), random.Next(12, 24), random.Next(1, 5)),
            _ => new ValueList([random.Next(24)])
        };
        CronField months = random.Next(4) switch
        {
            0 => new ValueList([random.Next(1, 13)]),
            1 => new Step(1, null, 2),
            _ => new AnyValue()
        };
        DayRule day = random.Next(5) switch
        {
            0 => new EveryDay(),
            1 => new DaysOfMonth(new ValueList([random.Next(1, 32)])),
            2 => new DaysOfMonth(new Step(random.Next(1, 15), random.Next(15, 32), random.Next(1, 6))),
            3 => new DaysOfMonth(new ValueList([random.Next(1, 15), random.Next(15, 32)])),
            _ => new DaysOfWeek(Enum.GetValues<DayOfWeek>().Where(_ => random.Next(2) == 0).DefaultIfEmpty(DayOfWeek.Monday).ToList())
        };

        return new CronSchedule(new ValueList([0]), minutes, hours, months, day, null);
    }
}
