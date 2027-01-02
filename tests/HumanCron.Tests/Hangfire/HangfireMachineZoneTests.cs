using HumanCron.Builders;
using HumanCron.Hangfire.Extensions;

namespace HumanCron.Tests.Hangfire;

/// <summary>
/// Until 0.10.0, the time zone of the computer could move a job. It must matter only for InLocalTime.
/// </summary>
[TestFixture]
[NonParallelizable]
[Platform(Exclude = "Win", Reason = "Windows has no TZ variable to change the time zone of the process")]
public class HangfireMachineZoneTests
{
    private const string MachineZone = "Asia/Tokyo";

    private MachineTimeZone _machine = null!;
    private RecordingJobStorage _storage = null!;

    private Dictionary<string, string> SavedJob => _storage.Jobs.Values.Single();

    [SetUp]
    public void SetUp()
    {
        _machine = new MachineTimeZone(MachineZone);
        _storage = new RecordingJobStorage();
    }

    [TearDown]
    public void TearDown()
    {
        _storage.Dispose();
        _machine.Dispose();
    }

    private static IEnumerable<TestCaseData> WithoutAZone()
    {
        yield return new TestCaseData(() => RecurringJobExtensions.AddOrUpdate("job", "every day at 2pm", () => SampleJob.Run())).SetArgDisplayNames("text");
        yield return new TestCaseData(() => Schedule.Every(1).Day().At(new TimeOnly(14, 0)).AddOrUpdateHangfireJob("job", () => SampleJob.Run()))
            .SetArgDisplayNames("fluent");
    }

    [TestCaseSource(nameof(WithoutAZone))]
    public void WithoutAZone_TheTimeIsNotMoved(Action addJob)
    {
        addJob();

        Assert.That(SavedJob["Cron"], Is.EqualTo("0 14 * * *"));
    }

    [TestCaseSource(nameof(WithoutAZone))]
    public void WithoutAZone_TheJobRunsInUtc(Action addJob)
    {
        addJob();

        Assert.That(SavedJob["TimeZoneId"], Is.EqualTo("UTC"));
    }

    [Test]
    public void InLocalTime_TheJobRunsInTheZoneOfTheComputer()
    {
        Schedule.Every(1).Day().InLocalTime().AddOrUpdateHangfireJob("job", () => SampleJob.Run());

        Assert.That(SavedJob["TimeZoneId"], Is.EqualTo(MachineZone));
    }
}
