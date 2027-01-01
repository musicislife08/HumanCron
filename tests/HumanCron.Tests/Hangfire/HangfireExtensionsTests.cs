using HumanCron.Builders;
using HumanCron.Hangfire.Extensions;

namespace HumanCron.Tests.Hangfire;

/// <summary>
/// What the extension methods write and refuse. <see cref="HangfireTimeZoneTests"/> checks what they save.
/// </summary>
[TestFixture]
public class HangfireExtensionsTests
{
    private static IEnumerable<TestCaseData> Schedules()
    {
        yield return Row(Schedule.Every(30).Seconds(), "*/30 * * * * *");
        yield return Row(Schedule.Every(15).Minutes(), "*/15 * * * *");
        yield return Row(Schedule.Every(6).Hours(), "0 */6 * * *");
        yield return Row(Schedule.Every(1).Day().At(new TimeOnly(14, 0)), "0 14 * * *");
        yield return Row(Schedule.Every(1).Day().At(new TimeOnly(14, 0, 30)), "30 0 14 * * *");
        yield return Row(Schedule.Every(1).Week(), "0 0 * * 0");
        yield return Row(Schedule.Every(1).Week().On(DayOfWeek.Monday), "0 0 * * 1");
        yield return Row(Schedule.Every(1).Day().OnWeekdays(), "0 0 * * 1-5");
        yield return Row(Schedule.Every(1).Day().At(new TimeOnly(9, 0)).OnWeekdays(), "0 9 * * 1-5");
        yield return Row(Schedule.Every(3).Months().OnDayOfMonth(15).At(new TimeOnly(9, 0)), "0 9 15 */3 *");

        static TestCaseData Row(ScheduleBuilder builder, string cron) => new TestCaseData(builder, cron).SetArgDisplayNames(builder.Build(), cron);
    }

    [TestCaseSource(nameof(Schedules))]
    public void ToHangfireCronExpression_IsExact(ScheduleBuilder builder, string cron) =>
        Assert.That(builder.ToHangfireCronExpression(), Is.EqualTo(cron));

    [Test]
    public void ToHangfireCronExpression_ScheduleHangfireCannotRun_Throws()
    {
        Assert.That(
            () => Schedule.Every(45).Minutes().ToHangfireCronExpression(),
            Throws.InvalidOperationException.With.Message.StartsWith(
                "Failed to convert schedule to Hangfire cron: Hangfire cannot run something every 45 minutes, because it starts counting again each hour."));
        Assert.That(
            () => Schedule.Every(1).Day().OnDayOfMonth(15).OnMonday().ToHangfireCronExpression(),
            Throws.InvalidOperationException.With.Message.Contains("both say which day to run"));
    }

    [Test]
    public void AddOrUpdateHangfireJob_ScheduleHangfireCannotRun_Throws() => Assert.That(
        () => Schedule.Every(2).Weeks().AddOrUpdateHangfireJob("job", () => SampleJob.Run()),
        Throws.InvalidOperationException.With.Message.Contains("Hangfire cannot run something every 2 weeks"));

    [TestCase("every blursday", "blursday")]
    [TestCase("every 45 minutes", "Hangfire cannot run something every 45 minutes")]
    [TestCase("", "cannot be empty")]
    public void AddOrUpdate_TextHangfireCannotRun_Throws(string phrase, string reason) => Assert.That(
        () => RecurringJobExtensions.AddOrUpdate("job", phrase, () => SampleJob.Run()),
        Throws.ArgumentException.With.Message.Contains(reason).And.Property(nameof(ArgumentException.ParamName)).EqualTo("naturalLanguageSchedule"));
}
