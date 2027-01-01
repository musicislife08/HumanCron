using NodaTime;

namespace HumanCron.Tests.Engines;

/// <summary>Checks that each engine runs expressions the way its scheduler does.</summary>
[TestFixture]
public class CronEngineTests
{
    private static readonly DateTimeZone Utc = DateTimeZone.Utc;

    // Tuesday, January 5, 2027, 12:00 UTC.
    private static readonly Instant From = Instant.FromUtc(2027, 1, 5, 12, 0);

    [Test]
    public void Hangfire_LastDay() => Assert.That(new HangfireEngine().Next("0 9 L * *", Utc, From, 2),
        Is.EqualTo(new[] { new LocalDateTime(2027, 1, 31, 9, 0), new LocalDateTime(2027, 2, 28, 9, 0) }));

    [Test]
    public void Hangfire_RunsSixFields() => Assert.That(new HangfireEngine().Next("30 0 9 * * *", Utc, From, 2),
        Is.EqualTo(new[] { new LocalDateTime(2027, 1, 6, 9, 0, 30), new LocalDateTime(2027, 1, 7, 9, 0, 30) }));

    [Test]
    public void NCrontab_RunsSixFields() => Assert.That(new NCrontabEngine().Next("0 0 9 * * *", Utc, From, 2),
        Is.EqualTo(new[] { new LocalDateTime(2027, 1, 6, 9, 0), new LocalDateTime(2027, 1, 7, 9, 0) }));

    [Test]
    public void NCrontab_RejectsLastDay() =>
        Assert.That(() => new NCrontabEngine().Next("0 0 9 L * *", Utc, From, 1), Throws.Exception);

    [Test]
    public void Quartz_WeekdayOneIsSunday() =>
        Assert.That(new QuartzEngine().Next("0 0 0 ? * 1", Utc, From, 1)[0].DayOfWeek, Is.EqualTo(IsoDayOfWeek.Sunday));
}
