using Hangfire;
using HumanCron.Builders;
using HumanCron.Hangfire;
using HumanCron.Hangfire.Extensions;
using HumanCron.Models;
using NodaTime;
using NodaTime.TimeZones;
using System.Globalization;

namespace HumanCron.Tests.Hangfire;

/// <summary>
/// Hangfire runs a job in the zone saved with it. The saved zone must be the one the caller chose, or UTC, and the
/// saved times must be the ones the caller wrote, whatever zone the machine is in.
/// </summary>
[TestFixture("America/Phoenix")]
[TestFixture("Asia/Tokyo")]
[NonParallelizable]
[Platform(Exclude = "Win", Reason = "Windows has no TZ variable to change the time zone of the process")]
public class HangfireTimeZoneTests(string machineZone)
{
    private const string NewYork = "America/New_York";
    private const string Denver = "America/Denver";

    /// <summary>The caller's zone, the zone in the options, the saved zone</summary>
    private static readonly string?[][] Zones =
    [
        [NewYork, null, NewYork],
        [NewYork, Denver, NewYork],
        ["UTC", Denver, "UTC"],
        [null, Denver, Denver],
        [null, null, "UTC"],
    ];

    private MachineTimeZone _machine = null!;
    private RecordingJobStorage _storage = null!;

    [SetUp]
    public void SetUp()
    {
        _machine = new MachineTimeZone(machineZone);
        _storage = new RecordingJobStorage();
    }

    [TearDown]
    public void TearDown()
    {
        _storage.Dispose();
        _machine.Dispose();
    }

    [TestCaseSource(nameof(Zones))]
    public void Text_SavesTheChosenZoneAndTheTimeAsWritten(string? user, string? inOptions, string saved)
    {
        AddWithText("every day at 2pm", Zone(user), Options(inOptions));

        AssertSaved("0 14 * * *", saved);
    }

    [TestCaseSource(nameof(Zones))]
    public void Fluent_SavesTheChosenZoneAndTheTimeAsWritten(string? user, string? inOptions, string saved)
    {
        var builder = Schedule.Every(1).Day().At(new TimeOnly(14, 0));
        AddWithBuilder(user is null ? builder : builder.InTimeZone(Zone(user)!), Options(inOptions));

        AssertSaved("0 14 * * *", saved);
    }

    [TestCaseSource(nameof(Zones))]
    public void FluentWithoutATime_RunsAtMidnightInTheChosenZone(string? user, string? inOptions, string saved)
    {
        var builder = Schedule.Every(1).Day();
        AddWithBuilder(user is null ? builder : builder.InTimeZone(Zone(user)!), Options(inOptions));

        AssertSaved("0 0 * * *", saved);
    }

    [Test]
    public void FluentInUtc_IsNotMoved()
    {
        AddWithBuilder(Schedule.Every(1).Day().InUtc(), Options(Denver));
        AssertSaved("0 0 * * *", "UTC");

        Assert.That(Schedule.Every(1).Week().OnMonday().InUtc().ToHangfireCronExpression(), Is.EqualTo("0 0 * * 1"));
    }

    [Test]
    public void FluentInLocalTime_IsAChoiceOfTheMachinesZone()
    {
        AddWithBuilder(Schedule.Every(1).Day().AtHour(23).InLocalTime(), Options(Denver));

        AssertSaved("0 23 * * *", machineZone);
    }

    [Test]
    public void NextRun_IsAtTheWrittenTimeInTheChosenZone()
    {
        AddWithText("every day at 2pm", Zone(NewYork), null);

        Assert.That(_storage.Jobs, Has.Count.EqualTo(4));
        foreach (var job in _storage.Jobs.Values)
        {
            var next = Instant.FromDateTimeOffset(DateTimeOffset.Parse(job["NextExecution"], CultureInfo.InvariantCulture));
            Assert.That(next.InZone(Zone(NewYork)!).TimeOfDay, Is.EqualTo(new LocalTime(14, 0)));
        }
    }

    [Test]
    public void OtherOptions_AreKeptAndTheCallersObjectIsNotChanged()
    {
        var options = Options(Denver)!;
        options.MisfireHandling = MisfireHandlingMode.Ignorable;

        AddWithText("every hour", Zone(NewYork), options);
        AddWithBuilder(Schedule.Every(1).Hour().InUtc(), options);

        Assert.That(options.TimeZone.Id, Is.EqualTo(Denver));
        Assert.That(_storage.Jobs.Values.Select(job => job["Misfire"]), Has.Exactly(8).EqualTo(MisfireHandlingMode.Ignorable.ToString("D")));
    }

    private static IEnumerable<TestCaseData> UnknownZones()
    {
        yield return new TestCaseData(DateTimeZone.ForOffset(Offset.FromHours(-7))).SetArgDisplayNames("fixed offset");
        yield return new TestCaseData(BclDateTimeZone.FromTimeZoneInfo(
            TimeZoneInfo.CreateCustomTimeZone("Nowhere/Here", TimeSpan.FromHours(3), "Here", "Here"))).SetArgDisplayNames("custom");
    }

    [TestCaseSource(nameof(UnknownZones))]
    public void ZoneTheSystemDoesNotKnow_IsAnError(DateTimeZone zone)
    {
        var message = $"This computer does not know the time zone \"{zone.Id}\", and Hangfire needs it to run the job. " +
                      "Use a zone such as \"America/New_York\".";

        Assert.That(
            () => RecurringJobExtensions.AddOrUpdate("job", "every day", () => SampleJob.Run(), zone),
            Throws.ArgumentException.With.Message.StartsWith(message).And.Property(nameof(ArgumentException.ParamName)).EqualTo("userTimeZone"));
        Assert.That(
            () => Schedule.Every(1).Day().InTimeZone(zone).AddOrUpdateHangfireJob("job", () => SampleJob.Run()),
            Throws.InvalidOperationException.With.Message.EqualTo(message));
        Assert.That(_storage.Jobs, Is.Empty);
    }

    /// <summary>The same phrase through each of the four overloads</summary>
    private static void AddWithText(string phrase, DateTimeZone? zone, RecurringJobOptions? options)
    {
        RecurringJobExtensions.AddOrUpdate("text", phrase, () => SampleJob.Run(), zone, options);
        RecurringJobExtensions.AddOrUpdate("text async", phrase, () => SampleJob.RunAsync(), zone, options);
        RecurringJobExtensions.AddOrUpdate<SampleJob>("text instance", phrase, job => job.RunOnInstance(), zone, options);
        RecurringJobExtensions.AddOrUpdate<SampleJob>("text instance async", phrase, job => job.RunOnInstanceAsync(), zone, options);
    }

    /// <summary>The same schedule through each of the four overloads</summary>
    private static void AddWithBuilder(ScheduleBuilder builder, RecurringJobOptions? options)
    {
        builder.AddOrUpdateHangfireJob("fluent", () => SampleJob.Run(), options);
        builder.AddOrUpdateHangfireJob("fluent async", () => SampleJob.RunAsync(), options);
        builder.AddOrUpdateHangfireJob<SampleJob>("fluent instance", job => job.RunOnInstance(), options);
        builder.AddOrUpdateHangfireJob<SampleJob>("fluent instance async", job => job.RunOnInstanceAsync(), options);
    }

    private void AssertSaved(string cron, string zoneId)
    {
        Assert.That(_storage.Jobs, Has.Count.EqualTo(4));
        foreach (var (id, job) in _storage.Jobs)
        {
            Assert.That(job["Cron"], Is.EqualTo(cron), id);
            Assert.That(job["TimeZoneId"], Is.EqualTo(zoneId), id);
        }
    }

    private static DateTimeZone? Zone(string? id) => id is null ? null : DateTimeZoneProviders.Tzdb[id];

    private static RecurringJobOptions? Options(string? zoneId) =>
        zoneId is null ? null : new RecurringJobOptions { TimeZone = TimeZoneInfo.FindSystemTimeZoneById(zoneId) };
}
