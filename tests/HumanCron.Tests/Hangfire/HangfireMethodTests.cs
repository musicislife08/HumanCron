using Hangfire;
using HumanCron.Builders;
using HumanCron.Hangfire.Extensions;
using NodaTime;

namespace HumanCron.Tests.Hangfire;

/// <summary>
/// What each of the eight methods hands to Hangfire. Only the saved job shows that.
/// </summary>
[TestFixture]
[NonParallelizable]
public class HangfireMethodTests
{
    private static readonly DateTimeZone NewYork = DateTimeZoneProviders.Tzdb["America/New_York"];

    private RecordingJobStorage _storage = null!;

    private Dictionary<string, string> SavedJob => _storage.Jobs.Values.Single();

    [SetUp]
    public void SetUp() => _storage = new RecordingJobStorage();

    [TearDown]
    public void TearDown() => _storage.Dispose();

    /// <summary>Each method with a job that runs every day at 2pm in New York</summary>
    private static IEnumerable<TestCaseData> Methods()
    {
        const string text = "every day at 2pm";

        yield return Method("text", options => RecurringJobExtensions.AddOrUpdate("job", text, () => SampleJob.Run(), NewYork, options));
        yield return Method("text, async", options => RecurringJobExtensions.AddOrUpdate("job", text, () => SampleJob.RunAsync(), NewYork, options));
        yield return Method("text, instance", options => RecurringJobExtensions.AddOrUpdate<SampleJob>("job", text, job => job.RunOnInstance(), NewYork, options));
        yield return Method(
            "text, instance, async", options => RecurringJobExtensions.AddOrUpdate<SampleJob>("job", text, job => job.RunOnInstanceAsync(), NewYork, options));
        yield return Method("fluent", options => Fluent().AddOrUpdateHangfireJob("job", () => SampleJob.Run(), options));
        yield return Method("fluent, async", options => Fluent().AddOrUpdateHangfireJob("job", () => SampleJob.RunAsync(), options));
        yield return Method("fluent, instance", options => Fluent().AddOrUpdateHangfireJob<SampleJob>("job", job => job.RunOnInstance(), options));
        yield return Method("fluent, instance, async", options => Fluent().AddOrUpdateHangfireJob<SampleJob>("job", job => job.RunOnInstanceAsync(), options));

        static TestCaseData Method(string name, Action<RecurringJobOptions?> addJob) => new TestCaseData(addJob).SetArgDisplayNames(name);
        static ScheduleBuilder Fluent() => Schedule.Every(1).Day().At(new TimeOnly(14, 0)).InTimeZone(NewYork);
    }

    [TestCaseSource(nameof(Methods))]
    public void Method_PassesTheCronText(Action<RecurringJobOptions?> addJob)
    {
        addJob(null);

        Assert.That(SavedJob["Cron"], Is.EqualTo("0 14 * * *"));
    }

    [TestCaseSource(nameof(Methods))]
    public void Method_PassesTheTimeZone(Action<RecurringJobOptions?> addJob)
    {
        addJob(null);

        Assert.That(SavedJob["TimeZoneId"], Is.EqualTo("America/New_York"));
    }

    [TestCaseSource(nameof(Methods))]
    public void Method_PassesTheOptions(Action<RecurringJobOptions?> addJob)
    {
        addJob(new RecurringJobOptions { MisfireHandling = MisfireHandlingMode.Ignorable });

        Assert.That(SavedJob["Misfire"], Is.EqualTo(MisfireHandlingMode.Ignorable.ToString("D")));
    }
}
