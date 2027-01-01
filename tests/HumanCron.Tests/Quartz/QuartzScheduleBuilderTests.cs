using HumanCron.Models.Internal;
using HumanCron.Models;
using HumanCron.Quartz;
using NodaTime;
using Quartz;
using IntervalUnit = HumanCron.Models.Internal.IntervalUnit;

namespace HumanCron.Tests.Quartz;

/// <summary>
/// Tests the timezone handling of QuartzScheduleBuilder
/// and schedule property configuration.
///
/// Testing Philosophy: We test that OUR code correctly sets properties on Quartz builders
/// (timezone, intervals, etc.), NOT Quartz's internal scheduling logic.
/// </summary>
[TestFixture]
public class QuartzScheduleBuilderTests
{
    // ========================================
    // Recurrence rules, and months and years that cron can say
    // ========================================

    [Test]
    public void Recurrence_BuildWithUtcTimezone_SetsTimeZoneToUtc()
    {
        // Arrange
        var spec = new ScheduleSpec
        {
            Interval = 2,
            Unit = IntervalUnit.Weeks,
            TimeZone = DateTimeZone.Utc
        };
        var builder = QuartzScheduleBuilder.Create();

        // Act - Build the schedule
        var scheduleBuilder = builder.Accept(spec).Schedule;

        // Create trigger to inspect properties WE set
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartNow()
            .Build();

        // Assert - Verify OUR code set the timezone correctly
        Assert.That(trigger, Is.InstanceOf<IRecurrenceTrigger>());
        var recurrenceTrigger = (IRecurrenceTrigger)trigger;
        Assert.That(recurrenceTrigger.TimeZone, Is.EqualTo(TimeZoneInfo.Utc));
    }

    [Test]
    public void Recurrence_BuildWithIanaTimezoneAmericaLosAngeles_SetsTimeZoneCorrectly()
    {
        // Arrange
        var spec = new ScheduleSpec
        {
            Interval = 2,
            Unit = IntervalUnit.Weeks,
            TimeZone = DateTimeZoneProviders.Tzdb["America/Los_Angeles"]
        };
        var builder = QuartzScheduleBuilder.Create();

        // Act
        var scheduleBuilder = builder.Accept(spec).Schedule;
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartNow()
            .Build();

        // Assert - Verify timezone ID contains Los_Angeles or Pacific
        Assert.That(trigger, Is.InstanceOf<IRecurrenceTrigger>());
        var recurrenceTrigger = (IRecurrenceTrigger)trigger;
        Assert.That(recurrenceTrigger.TimeZone.Id, Does.Contain("Los_Angeles").Or.Contains("Pacific"));
    }

    [Test]
    public void Recurrence_BuildWithIanaTimezoneAmericaNewYork_SetsTimeZoneCorrectly()
    {
        // Arrange
        var spec = new ScheduleSpec
        {
            Interval = 5,
            Unit = IntervalUnit.Months,
            TimeZone = DateTimeZoneProviders.Tzdb["America/New_York"]
        };
        var builder = QuartzScheduleBuilder.Create();

        // Act
        var scheduleBuilder = builder.Accept(spec).Schedule;
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartNow()
            .Build();

        // Assert - Verify timezone ID contains New_York or Eastern
        Assert.That(trigger, Is.InstanceOf<IRecurrenceTrigger>());
        var recurrenceTrigger = (IRecurrenceTrigger)trigger;
        Assert.That(recurrenceTrigger.TimeZone.Id, Does.Contain("New_York").Or.Contains("Eastern"));
    }

    [Test]
    public void Recurrence_BuildWithNullTimezone_UsesSystemDefault()
    {
        // Arrange - ScheduleSpec defaults TimeZone to system default if not set
        var spec = new ScheduleSpec
        {
            Interval = 3,
            Unit = IntervalUnit.Weeks
            // TimeZone not set, uses system default from ScheduleSpec
        };
        var builder = QuartzScheduleBuilder.Create();

        // Act
        var scheduleBuilder = builder.Accept(spec).Schedule;
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartNow()
            .Build();

        // Assert - Verify trigger has a timezone set (should be system default from spec)
        Assert.That(trigger, Is.InstanceOf<IRecurrenceTrigger>());
        var recurrenceTrigger = (IRecurrenceTrigger)trigger;
        Assert.That(recurrenceTrigger.TimeZone, Is.Not.Null);

        // Verify it matches the system default timezone
        var expectedTimeZone = TimeZoneInfo.FindSystemTimeZoneById(
            DateTimeZoneProviders.Tzdb.GetSystemDefault().Id);
        Assert.That(recurrenceTrigger.TimeZone.Id, Is.EqualTo(expectedTimeZone.Id));
    }

    [Test]
    public void Recurrence_Build3WeekInterval_CountsEveryThirdWeek()
    {
        // Arrange
        var spec = new ScheduleSpec
        {
            Interval = 3,
            Unit = IntervalUnit.Weeks,
            TimeZone = DateTimeZone.Utc
        };
        var builder = QuartzScheduleBuilder.Create();

        // Act
        var scheduleBuilder = builder.Accept(spec).Schedule;
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartNow()
            .Build();

        // Assert - Verify our code set the interval properties correctly
        Assert.That(trigger, Is.InstanceOf<IRecurrenceTrigger>());
        var recurrenceTrigger = (IRecurrenceTrigger)trigger;
        Assert.That(recurrenceTrigger.RecurrenceRule, Is.EqualTo("FREQ=WEEKLY;INTERVAL=3;WKST=SU"));
    }

    [Test]
    public void Cron_BuildMonthlyInterval_RunsOnTheFirst()
    {
        // Arrange
        var spec = new ScheduleSpec
        {
            Interval = 1,
            Unit = IntervalUnit.Months,
            TimeZone = DateTimeZone.Utc
        };
        var builder = QuartzScheduleBuilder.Create();

        // Act
        var scheduleBuilder = builder.Accept(spec).Schedule;
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartNow()
            .Build();

        // Assert - cron says this exactly
        Assert.That(trigger, Is.InstanceOf<ICronTrigger>());
        Assert.That(((ICronTrigger)trigger).CronExpressionString, Is.EqualTo("0 0 0 1 * ?"));
    }

    [Test]
    public void Cron_BuildYearlyInterval_RunsOnJanuary1()
    {
        // Arrange
        var spec = new ScheduleSpec
        {
            Interval = 1,
            Unit = IntervalUnit.Years,
            TimeZone = DateTimeZone.Utc
        };
        var builder = QuartzScheduleBuilder.Create();

        // Act
        var scheduleBuilder = builder.Accept(spec).Schedule;
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartNow()
            .Build();

        // Assert - cron says this exactly
        Assert.That(trigger, Is.InstanceOf<ICronTrigger>());
        Assert.That(((ICronTrigger)trigger).CronExpressionString, Is.EqualTo("0 0 0 1 1 ?"));
    }

    [Test]
    public void Recurrence_BuildWithDayPattern_RunsOnThoseDays()
    {
        var spec = new ScheduleSpec
        {
            Interval = 2,
            Unit = IntervalUnit.Weeks,
            DayPattern = DayPattern.Weekdays,
            TimeZone = DateTimeZone.Utc
        };

        var trigger = QuartzScheduleBuilder.Create().Accept(spec).Schedule.Build();

        Assert.That(((IRecurrenceTrigger)trigger).RecurrenceRule,
            Is.EqualTo("FREQ=WEEKLY;INTERVAL=2;WKST=SU;BYDAY=MO,TU,WE,TH,FR;BYHOUR=0;BYMINUTE=0;BYSECOND=0"));
    }

    /// <summary>
    /// Quartz.NET issue 1035 (a week interval ignoring StartAt) forced HumanCron 0.8 and earlier
    /// to express week intervals as days. Quartz 4 respects StartAt for week intervals, so the
    /// builder emits weeks again. This test guards the original symptom: the first fire must be
    /// exactly the StartAt instant and the second one interval later.
    /// </summary>
    [Test]
    public void Recurrence_WeekIntervalWithFutureStartAt_FirstFireIsStartAt()
    {
        // Arrange
        var spec = new ScheduleSpec
        {
            Interval = 3,
            Unit = IntervalUnit.Weeks,
            TimeZone = DateTimeZone.Utc
        };
        var startAt = new DateTimeOffset(2030, 1, 6, 14, 0, 0, TimeSpan.Zero);

        // Act
        var trigger = TriggerBuilder.Create()
            .WithSchedule(QuartzScheduleBuilder.Create().Accept(spec).Schedule)
            .StartAt(startAt)
            .Build();
        var first = trigger.GetFireTimeAfter(startAt.AddSeconds(-1));
        var second = trigger.GetFireTimeAfter(first!.Value);

        // Assert
        Assert.That(first, Is.EqualTo(startAt));
        Assert.That(second, Is.EqualTo(startAt.AddDays(21)));
    }

    // ========================================
    // Cron
    // ========================================

    [Test]
    public void Cron_BuildWithUtcTimezone_SetsTimeZoneToUtc()
    {
        // Arrange
        var spec = new ScheduleSpec
        {
            Interval = 1,
            Unit = IntervalUnit.Days,
            TimeZone = DateTimeZone.Utc
        };
        var builder = QuartzScheduleBuilder.Create();

        // Act - Build the schedule
        var scheduleBuilder = builder.Accept(spec).Schedule;

        // Create trigger to inspect properties WE set
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartNow()
            .Build();

        // Assert - Verify OUR code set the timezone correctly
        Assert.That(trigger, Is.InstanceOf<ICronTrigger>());
        var cronTrigger = (ICronTrigger)trigger;
        Assert.That(cronTrigger.TimeZone, Is.EqualTo(TimeZoneInfo.Utc));
    }

    [Test]
    public void Cron_BuildWithIanaTimezoneAmericaNewYork_SetsTimeZoneCorrectly()
    {
        // Arrange
        var spec = new ScheduleSpec
        {
            Interval = 1,
            Unit = IntervalUnit.Days,
            TimeZone = DateTimeZoneProviders.Tzdb["America/New_York"]
        };
        var builder = QuartzScheduleBuilder.Create();

        // Act
        var scheduleBuilder = builder.Accept(spec).Schedule;
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartNow()
            .Build();

        // Assert - Verify timezone ID contains New_York or Eastern
        Assert.That(trigger, Is.InstanceOf<ICronTrigger>());
        var cronTrigger = (ICronTrigger)trigger;
        Assert.That(cronTrigger.TimeZone.Id, Does.Contain("New_York").Or.Contains("Eastern"));
    }

    [Test]
    public void Cron_BuildWithIanaTimezoneAmericaLosAngeles_SetsTimeZoneCorrectly()
    {
        // Arrange
        var spec = new ScheduleSpec
        {
            Interval = 1,
            Unit = IntervalUnit.Days,
            TimeZone = DateTimeZoneProviders.Tzdb["America/Los_Angeles"]
        };
        var builder = QuartzScheduleBuilder.Create();

        // Act
        var scheduleBuilder = builder.Accept(spec).Schedule;
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartNow()
            .Build();

        // Assert - Verify timezone ID contains Los_Angeles or Pacific
        Assert.That(trigger, Is.InstanceOf<ICronTrigger>());
        var cronTrigger = (ICronTrigger)trigger;
        Assert.That(cronTrigger.TimeZone.Id, Does.Contain("Los_Angeles").Or.Contains("Pacific"));
    }

    [Test]
    public void Cron_BuildWithIanaTimezoneEuropeLondon_SetsTimeZoneCorrectly()
    {
        // Arrange
        var spec = new ScheduleSpec
        {
            Interval = 1,
            Unit = IntervalUnit.Days,
            TimeZone = DateTimeZoneProviders.Tzdb["Europe/London"]
        };
        var builder = QuartzScheduleBuilder.Create();

        // Act
        var scheduleBuilder = builder.Accept(spec).Schedule;
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartNow()
            .Build();

        // Assert - Verify timezone ID contains London or GMT
        Assert.That(trigger, Is.InstanceOf<ICronTrigger>());
        var cronTrigger = (ICronTrigger)trigger;
        Assert.That(cronTrigger.TimeZone.Id, Does.Contain("London").Or.Contains("GMT"));
    }

    [Test]
    public void Cron_BuildDailyScheduleWithTime_GeneratesCorrectCronExpression()
    {
        // Arrange - Daily at 2:30pm
        var spec = new ScheduleSpec
        {
            Interval = 1,
            Unit = IntervalUnit.Days,
            TimeOfDay = new TimeOnly(14, 30),
            TimeZone = DateTimeZone.Utc
        };
        var builder = QuartzScheduleBuilder.Create();

        // Act
        var scheduleBuilder = builder.Accept(spec).Schedule;
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartNow()
            .Build();

        // Assert - Verify trigger type and cron expression format
        Assert.That(trigger, Is.InstanceOf<ICronTrigger>());
        var cronTrigger = (ICronTrigger)trigger;

        // Quartz cron format: second minute hour day month dayOfWeek
        // Daily at 14:30 should be: "0 30 14 * * ?"
        Assert.That(cronTrigger.CronExpressionString, Is.EqualTo("0 30 14 * * ?"));
    }

    [Test]
    public void Cron_BuildDailyScheduleOnWeekdays_GeneratesCorrectCronExpression()
    {
        // Arrange - Daily on weekdays at midnight
        var spec = new ScheduleSpec
        {
            Interval = 1,
            Unit = IntervalUnit.Days,
            DayPattern = DayPattern.Weekdays,
            TimeZone = DateTimeZone.Utc
        };
        var builder = QuartzScheduleBuilder.Create();

        // Act
        var scheduleBuilder = builder.Accept(spec).Schedule;
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartNow()
            .Build();

        // Assert - Verify cron expression for weekdays
        Assert.That(trigger, Is.InstanceOf<ICronTrigger>());
        var cronTrigger = (ICronTrigger)trigger;

        // Weekdays at midnight: "0 0 0 ? * MON-FRI"
        Assert.That(cronTrigger.CronExpressionString, Is.EqualTo("0 0 0 ? * MON-FRI"));
    }

    [Test]
    public void Cron_BuildWeeklyScheduleOnSpecificDay_GeneratesCorrectCronExpression()
    {
        // Arrange - Weekly on Tuesday at 9:00am
        var spec = new ScheduleSpec
        {
            Interval = 1,
            Unit = IntervalUnit.Days,
            DayOfWeek = DayOfWeek.Tuesday,
            TimeOfDay = new TimeOnly(9, 0),
            TimeZone = DateTimeZone.Utc
        };
        var builder = QuartzScheduleBuilder.Create();

        // Act
        var scheduleBuilder = builder.Accept(spec).Schedule;
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartNow()
            .Build();

        // Assert - Verify cron expression for specific day
        Assert.That(trigger, Is.InstanceOf<ICronTrigger>());
        var cronTrigger = (ICronTrigger)trigger;

        // Tuesday at 9am: "0 0 9 ? * TUE"
        Assert.That(cronTrigger.CronExpressionString, Is.EqualTo("0 0 9 ? * TUE"));
    }

    [Test]
    public void Cron_BuildWithDefaultTimezone_UsesSystemDefault()
    {
        // Arrange - ScheduleSpec defaults TimeZone to system default if not set
        var spec = new ScheduleSpec
        {
            Interval = 1,
            Unit = IntervalUnit.Days
            // TimeZone not set, uses system default from ScheduleSpec
        };
        var builder = QuartzScheduleBuilder.Create();

        // Act
        var scheduleBuilder = builder.Accept(spec).Schedule;
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartNow()
            .Build();

        // Assert - Verify trigger has a timezone set (should be system default from spec)
        Assert.That(trigger, Is.InstanceOf<ICronTrigger>());
        var cronTrigger = (ICronTrigger)trigger;
        Assert.That(cronTrigger.TimeZone, Is.Not.Null);

        // Verify it matches the system default timezone
        var expectedTimeZone = TimeZoneInfo.FindSystemTimeZoneById(
            DateTimeZoneProviders.Tzdb.GetSystemDefault().Id);
        Assert.That(cronTrigger.TimeZone.Id, Is.EqualTo(expectedTimeZone.Id));
    }

    [Test]
    public void Cron_BuildEvery30Seconds_GeneratesCorrectCronExpression()
    {
        // Arrange
        var spec = new ScheduleSpec
        {
            Interval = 30,
            Unit = IntervalUnit.Seconds,
            TimeZone = DateTimeZone.Utc
        };
        var builder = QuartzScheduleBuilder.Create();

        // Act
        var scheduleBuilder = builder.Accept(spec).Schedule;
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartNow()
            .Build();

        // Assert - Verify cron expression for seconds interval
        Assert.That(trigger, Is.InstanceOf<ICronTrigger>());
        var cronTrigger = (ICronTrigger)trigger;

        // Every 30 seconds: "*/30 * * * * ?"
        Assert.That(cronTrigger.CronExpressionString, Is.EqualTo("*/30 * * * * ?"));
    }

    [Test]
    public void Cron_BuildEvery15Minutes_GeneratesCorrectCronExpression()
    {
        // Arrange
        var spec = new ScheduleSpec
        {
            Interval = 15,
            Unit = IntervalUnit.Minutes,
            TimeZone = DateTimeZone.Utc
        };
        var builder = QuartzScheduleBuilder.Create();

        // Act
        var scheduleBuilder = builder.Accept(spec).Schedule;
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartNow()
            .Build();

        // Assert - Verify cron expression for minutes interval
        Assert.That(trigger, Is.InstanceOf<ICronTrigger>());
        var cronTrigger = (ICronTrigger)trigger;

        // Every 15 minutes: "0 */15 * * * ?"
        Assert.That(cronTrigger.CronExpressionString, Is.EqualTo("0 */15 * * * ?"));
    }

    [Test]
    public void Cron_BuildEvery6Hours_GeneratesCorrectCronExpression()
    {
        // Arrange
        var spec = new ScheduleSpec
        {
            Interval = 6,
            Unit = IntervalUnit.Hours,
            TimeZone = DateTimeZone.Utc
        };
        var builder = QuartzScheduleBuilder.Create();

        // Act
        var scheduleBuilder = builder.Accept(spec).Schedule;
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartNow()
            .Build();

        // Assert - Verify cron expression for hours interval
        Assert.That(trigger, Is.InstanceOf<ICronTrigger>());
        var cronTrigger = (ICronTrigger)trigger;

        // Every 6 hours starting at midnight: "0 0 */6 * * ?"
        Assert.That(cronTrigger.CronExpressionString, Is.EqualTo("0 0 */6 * * ?"));
    }

    // ========================================
    // Timezone Edge Cases
    // ========================================

    [TestCase("America/Chicago")]
    [TestCase("Europe/Paris")]
    [TestCase("Asia/Tokyo")]
    [TestCase("Australia/Sydney")]
    public void Recurrence_BuildWithVariousIanaTimezones_SetsTimeZoneCorrectly(string ianaTimezoneId)
    {
        // Arrange
        var spec = new ScheduleSpec
        {
            Interval = 2,
            Unit = IntervalUnit.Weeks,
            TimeZone = DateTimeZoneProviders.Tzdb[ianaTimezoneId]
        };
        var builder = QuartzScheduleBuilder.Create();

        // Act
        var scheduleBuilder = builder.Accept(spec).Schedule;
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartNow()
            .Build();

        // Assert - Verify timezone is set and not null
        Assert.That(trigger, Is.InstanceOf<IRecurrenceTrigger>());
        var recurrenceTrigger = (IRecurrenceTrigger)trigger;
        Assert.That(recurrenceTrigger.TimeZone, Is.Not.Null);

        // Verify timezone ID contains part of the IANA ID (converted to BCL format)
        // BCL may use different naming conventions, so we check for key parts
        var cityName = ianaTimezoneId.Split('/').Last();
        Assert.That(recurrenceTrigger.TimeZone.Id, Does.Contain(cityName).IgnoreCase
            .Or.Not.EqualTo(TimeZoneInfo.Utc.Id)); // At minimum, not UTC
    }

    [TestCase("America/Chicago")]
    [TestCase("Europe/Paris")]
    [TestCase("Asia/Tokyo")]
    [TestCase("Australia/Sydney")]
    public void Cron_BuildWithVariousIanaTimezones_SetsTimeZoneCorrectly(string ianaTimezoneId)
    {
        // Arrange
        var spec = new ScheduleSpec
        {
            Interval = 1,
            Unit = IntervalUnit.Days,
            TimeZone = DateTimeZoneProviders.Tzdb[ianaTimezoneId]
        };
        var builder = QuartzScheduleBuilder.Create();

        // Act
        var scheduleBuilder = builder.Accept(spec).Schedule;
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartNow()
            .Build();

        // Assert - Verify timezone is set and not null
        Assert.That(trigger, Is.InstanceOf<ICronTrigger>());
        var cronTrigger = (ICronTrigger)trigger;
        Assert.That(cronTrigger.TimeZone, Is.Not.Null);

        // Verify timezone ID contains part of the IANA ID (converted to BCL format)
        var cityName = ianaTimezoneId.Split('/').Last();
        Assert.That(cronTrigger.TimeZone.Id, Does.Contain(cityName).IgnoreCase
            .Or.Not.EqualTo(TimeZoneInfo.Utc.Id)); // At minimum, not UTC
    }
}
