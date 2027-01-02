using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using HumanCron.Quartz;
using HumanCron.Tests.Parsing;
using Quartz;
using NodaTime;
using NodaTime.Testing;
using IntervalUnit = HumanCron.Models.Internal.IntervalUnit;

namespace HumanCron.Tests.Quartz;

/// <summary>
/// Tests end-to-end conversion from natural language → ScheduleSpec → Quartz schedule
/// </summary>
[TestFixture]
public class QuartzConversionTests
{
    private NaturalLanguageParser _parser = null!;
    private QuartzScheduleBuilder _quartzBuilder = null!;

    [SetUp]
    public void SetUp()
    {
        _parser = new NaturalLanguageParser();
        // Use FakeClock for deterministic testing - set to Jan 15, 2025 at 10:00 UTC
        var fakeClock = new FakeClock(Instant.FromUtc(2025, 1, 15, 10, 0));
        _quartzBuilder = new QuartzScheduleBuilder(fakeClock);
    }

    [Test]
    public void Convert_SimpleSecondInterval_CreatesCronSchedule()
    {
        // Arrange
        var parseResult = _parser.Parse("every 30 seconds", new ScheduleParserOptions { TimeZone = DateTimeZone.Utc });
        Assert.That(parseResult, Is.TypeOf<ParseResult<ScheduleSpec>.Success>());
        var spec = ((ParseResult<ScheduleSpec>.Success)parseResult).Value;

        // Act
        var scheduleBuilder = _quartzBuilder.Accept(spec).Schedule;

        // Assert
        Assert.That(scheduleBuilder, Is.TypeOf<CronScheduleBuilder>());
        var cronBuilder = (CronScheduleBuilder)scheduleBuilder;

        // Verify it creates a valid trigger
        var trigger = TriggerBuilder.Create()
            .WithSchedule(cronBuilder)
            .StartNow()
            .Build();

        Assert.That(trigger, Is.Not.Null);
        var nextFireTime = trigger.GetFireTimeAfter(DateTimeOffset.UtcNow);
        Assert.That(nextFireTime, Is.Not.Null);
    }

    [Test]
    public void Convert_SimpleMinuteInterval_CreatesCronSchedule()
    {
        // Arrange
        var parseResult = _parser.Parse("every 15 minutes", new ScheduleParserOptions { TimeZone = DateTimeZone.Utc });
        var spec = ((ParseResult<ScheduleSpec>.Success)parseResult).Value;

        // Act
        var scheduleBuilder = _quartzBuilder.Accept(spec).Schedule;

        // Assert
        Assert.That(scheduleBuilder, Is.TypeOf<CronScheduleBuilder>());
    }

    [Test]
    public void Convert_DailyAt2pm_CreatesCronSchedule()
    {
        // Arrange
        var parseResult = _parser.Parse("every day at 2pm", new ScheduleParserOptions { TimeZone = DateTimeZone.Utc });
        var spec = ((ParseResult<ScheduleSpec>.Success)parseResult).Value;

        // Act
        var scheduleBuilder = _quartzBuilder.Accept(spec).Schedule;

        // Assert
        Assert.That(scheduleBuilder, Is.TypeOf<CronScheduleBuilder>());
    }

    [Test]
    public void Convert_DailyOnMonday_CreatesCronSchedule()
    {
        // Arrange
        var parseResult = _parser.Parse("every monday", new ScheduleParserOptions { TimeZone = DateTimeZone.Utc });
        var spec = ((ParseResult<ScheduleSpec>.Success)parseResult).Value;

        // Act
        var scheduleBuilder = _quartzBuilder.Accept(spec).Schedule;

        // Assert
        Assert.That(scheduleBuilder, Is.TypeOf<CronScheduleBuilder>());
    }

    [Test]
    public void Convert_DailyOnWeekdays_CreatesCronSchedule()
    {
        // Arrange
        var parseResult = _parser.Parse("every weekday", new ScheduleParserOptions { TimeZone = DateTimeZone.Utc });
        var spec = ((ParseResult<ScheduleSpec>.Success)parseResult).Value;

        // Act
        var scheduleBuilder = _quartzBuilder.Accept(spec).Schedule;

        // Assert
        Assert.That(scheduleBuilder, Is.TypeOf<CronScheduleBuilder>());
    }

    [Test]
    public void Convert_WeeklyOnTuesdayAt2pm_CreatesCronSchedule()
    {
        // Arrange
        var parseResult = _parser.Parse("every tuesday at 2pm", new ScheduleParserOptions { TimeZone = DateTimeZone.Utc });
        var spec = ((ParseResult<ScheduleSpec>.Success)parseResult).Value;

        // Act
        var scheduleBuilder = _quartzBuilder.Accept(spec).Schedule;

        // Assert
        Assert.That(scheduleBuilder, Is.TypeOf<CronScheduleBuilder>());
    }

    [Test]
    public void Convert_MultiWeekInterval_CreatesRecurrenceSchedule()
    {
        // Arrange
        var parseResult = _parser.Parse("every 2 weeks", new ScheduleParserOptions { TimeZone = DateTimeZone.Utc });
        var spec = ((ParseResult<ScheduleSpec>.Success)parseResult).Value;

        // Act
        var scheduleBuilder = _quartzBuilder.Accept(spec).Schedule;

        // Assert
        Assert.That(scheduleBuilder, Is.TypeOf<RecurrenceScheduleBuilder>());
    }

    [Test]
    public void Convert_MonthlyInterval_CreatesCronSchedule()
    {
        // Arrange
        var parseResult = _parser.Parse("every month", new ScheduleParserOptions { TimeZone = DateTimeZone.Utc });
        var spec = ((ParseResult<ScheduleSpec>.Success)parseResult).Value;

        // Act
        var scheduleBuilder = _quartzBuilder.Accept(spec).Schedule;

        // Assert
        Assert.That(scheduleBuilder, Is.TypeOf<CronScheduleBuilder>());
    }

    [Test]
    public void Convert_QuarterlyInterval_CreatesCronSchedule()
    {
        // Arrange
        var parseResult = _parser.Parse("every 3 months", new ScheduleParserOptions { TimeZone = DateTimeZone.Utc });
        var spec = ((ParseResult<ScheduleSpec>.Success)parseResult).Value;

        // Act
        var scheduleBuilder = _quartzBuilder.Accept(spec).Schedule;

        // Assert
        Assert.That(scheduleBuilder, Is.TypeOf<CronScheduleBuilder>());
    }

    [Test]
    public void Convert_YearlyInterval_CreatesCronSchedule()
    {
        // Arrange
        var parseResult = _parser.Parse("every year", new ScheduleParserOptions { TimeZone = DateTimeZone.Utc });
        var spec = ((ParseResult<ScheduleSpec>.Success)parseResult).Value;

        // Act
        var scheduleBuilder = _quartzBuilder.Accept(spec).Schedule;

        // Assert
        Assert.That(scheduleBuilder, Is.TypeOf<CronScheduleBuilder>());
    }

    [Test]
    public void Convert_EndToEnd_CreatesValidTrigger()
    {
        // Arrange - Parse natural language
        var parseResult = _parser.Parse("every weekday at 9am", new ScheduleParserOptions { TimeZone = DateTimeZone.Utc });
        Assert.That(parseResult, Is.TypeOf<ParseResult<ScheduleSpec>.Success>());
        var spec = ((ParseResult<ScheduleSpec>.Success)parseResult).Value;

        // Act - Convert to Quartz schedule
        var scheduleBuilder = _quartzBuilder.Accept(spec).Schedule;

        // Build a complete trigger
        var trigger = TriggerBuilder.Create()
            .WithIdentity("test-trigger")
            .WithSchedule(scheduleBuilder)
            .StartNow()  // Triggers need a start time
            .Build();

        // Assert - Trigger is valid and can compute next fire times
        Assert.That(trigger, Is.Not.Null);
        var nextFireTime = trigger.GetFireTimeAfter(DateTimeOffset.UtcNow);
        Assert.That(nextFireTime, Is.Not.Null);
    }

    [TestCase("every 30 seconds")]
    [TestCase("every 15 minutes")]
    [TestCase("every 6 hours")]
    [TestCase("every day")]
    [TestCase("every week")]
    [TestCase("every day at 2pm")]
    [TestCase("every monday")]
    [TestCase("every tuesday at 2pm")]
    public void Convert_CronPatterns_CreateValidTriggers(string pattern)
    {
        // Arrange
        var parseResult = _parser.Parse(pattern, new ScheduleParserOptions { TimeZone = DateTimeZone.Utc });
        Assert.That(parseResult, Is.TypeOf<ParseResult<ScheduleSpec>.Success>());
        var spec = ((ParseResult<ScheduleSpec>.Success)parseResult).Value;

        // Act
        var scheduleBuilder = _quartzBuilder.Accept(spec).Schedule;
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartNow()  // Triggers need a start time
            .Build();

        // Assert
        Assert.That(trigger, Is.Not.Null);

        // Compute fire times explicitly (triggers need to be associated with a scheduler or computed manually)
        var nextFireTime = trigger.GetFireTimeAfter(DateTimeOffset.UtcNow);
        Assert.That(nextFireTime, Is.Not.Null, $"Pattern '{pattern}' should have a next fire time");
    }

    [TestCase("every 2 weeks")]
    [TestCase("every 3 weeks")]
    [TestCase("every month")]
    [TestCase("every 3 months")]
    [TestCase("every year")]
    public void Convert_LongIntervalPatterns_CreateValidTriggers(string pattern)
    {
        // Arrange
        var parseResult = _parser.Parse(pattern, new ScheduleParserOptions { TimeZone = DateTimeZone.Utc });
        Assert.That(parseResult, Is.TypeOf<ParseResult<ScheduleSpec>.Success>());
        var spec = ((ParseResult<ScheduleSpec>.Success)parseResult).Value;

        // Act
        var scheduleBuilder = _quartzBuilder.Accept(spec).Schedule;
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartNow()
            .Build();

        // Assert
        Assert.That(trigger, Is.Not.Null);
        var nextFireTime = trigger.GetFireTimeAfter(DateTimeOffset.UtcNow);
        Assert.That(nextFireTime, Is.Not.Null, $"Pattern '{pattern}' should have a next fire time");
    }

    // ========================================
    // Start Time Calculation Tests
    // ========================================

    [Test]
    public void CalculateStartTime_MultiWeekWithDayOfWeek_ReturnsNextOccurrence()
    {
        // Arrange - "every 2 weeks on sunday" should calculate next Sunday as start time
        var spec = new ScheduleSpec
        {
            Interval = 2,
            Unit = IntervalUnit.Weeks,
            DayOfWeek = DayOfWeek.Sunday,
            TimeZone = DateTimeZone.Utc // the start is compared in UTC
        };

        // Use a fixed reference time (Wednesday 2025-01-15 10:00 UTC)
        var referenceTime = new DateTimeOffset(2025, 1, 15, 10, 0, 0, TimeSpan.Zero);

        // Act
        var startTime = new QuartzScheduleBuilder(new FakeClock(Instant.FromDateTimeOffset(referenceTime))).Accept(spec).StartAt;

        // Assert - Should be next Sunday (2025-01-19 00:00 UTC)
        Assert.That(startTime, Is.Not.Null);
        Assert.That(startTime!.Value.DayOfWeek, Is.EqualTo(DayOfWeek.Sunday));
        Assert.That(startTime.Value.Date, Is.EqualTo(new DateTime(2025, 1, 19)));
    }

    [Test]
    public void CalculateStartTime_MultiWeekWithDayAndTime_ReturnsNextOccurrenceAtTime()
    {
        // Arrange - "every 2 weeks on sunday at 2pm" (uses Local timezone by default)
        var spec = new ScheduleSpec
        {
            Interval = 2,
            Unit = IntervalUnit.Weeks,
            DayOfWeek = DayOfWeek.Sunday,
            TimeOfDay = new TimeOnly(14, 0)
        };

        var referenceTime = new DateTimeOffset(2025, 1, 15, 10, 0, 0, TimeSpan.Zero);

        // Act
        var startTime = new QuartzScheduleBuilder(new FakeClock(Instant.FromDateTimeOffset(referenceTime))).Accept(spec).StartAt;

        // Assert - Should be next Sunday at 2pm in Local timezone
        Assert.That(startTime, Is.Not.Null);
        Assert.That(startTime!.Value.DayOfWeek, Is.EqualTo(DayOfWeek.Sunday));

        // Convert to local time to verify the hour/minute
        var localStartTime = TimeZoneInfo.ConvertTime(startTime.Value, TimeZoneInfo.Local);
        Assert.That(localStartTime.Hour, Is.EqualTo(14));
        Assert.That(localStartTime.Minute, Is.EqualTo(0));
    }

    [Test]
    public void CalculateStartTime_MonthlyWithDayOfMonth_ReturnsNextOccurrence()
    {
        // Arrange - "every 5 months on 15"
        var spec = new ScheduleSpec
        {
            Interval = 5,
            Unit = IntervalUnit.Months,
            DayOfMonth = 15,
            TimeZone = DateTimeZone.Utc // the start is compared in UTC
        };

        // Reference time: Jan 10, 2025
        var referenceTime = new DateTimeOffset(2025, 1, 10, 10, 0, 0, TimeSpan.Zero);

        // Act
        var startTime = new QuartzScheduleBuilder(new FakeClock(Instant.FromDateTimeOffset(referenceTime))).Accept(spec).StartAt;

        // Assert - Should be Jan 15, 2025
        Assert.That(startTime, Is.Not.Null);
        Assert.That(startTime!.Value.Day, Is.EqualTo(15));
        Assert.That(startTime.Value.Month, Is.EqualTo(1));
    }

    [Test]
    public void CalculateStartTime_CronSchedule_ReturnsNull()
    {
        // Arrange - "every sunday" uses CronSchedule, doesn't need start time calculation
        var spec = new ScheduleSpec
        {
            Interval = 1,
            Unit = IntervalUnit.Weeks,
            DayOfWeek = DayOfWeek.Sunday
        };

        // Act
        var startTime = _quartzBuilder.Accept(spec).StartAt;

        // Assert - Should return null (Cron handles this natively)
        Assert.That(startTime, Is.Null);
    }

    [Test]
    public void Convert_MultiWeekWithDayOfWeek_CreatesValidTrigger()
    {
        // Arrange - "every 2 weeks on sunday" full integration test
        var spec = new ScheduleSpec
        {
            Interval = 2,
            Unit = IntervalUnit.Weeks,
            DayOfWeek = DayOfWeek.Sunday
        };

        var referenceTime = new DateTimeOffset(2025, 1, 15, 10, 0, 0, TimeSpan.Zero);

        // Act - Build schedule and calculate start time
        var scheduleBuilder = _quartzBuilder.Accept(spec).Schedule;
        var startTime = new QuartzScheduleBuilder(new FakeClock(Instant.FromDateTimeOffset(referenceTime))).Accept(spec).StartAt;

        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartAt(startTime ?? DateTimeOffset.UtcNow)
            .Build();

        // Assert
        Assert.That(trigger, Is.Not.Null);
        Assert.That(scheduleBuilder, Is.TypeOf<RecurrenceScheduleBuilder>());

        // Verify first fire time is on Sunday
        var firstFireTime = trigger.GetFireTimeAfter(referenceTime);
        Assert.That(firstFireTime, Is.Not.Null);
        Assert.That(firstFireTime!.Value.DayOfWeek, Is.EqualTo(DayOfWeek.Sunday));

        // Verify second fire time is 2 weeks later (also Sunday)
        var secondFireTime = trigger.GetFireTimeAfter(firstFireTime.Value);
        Assert.That(secondFireTime, Is.Not.Null);
        Assert.That(secondFireTime!.Value.DayOfWeek, Is.EqualTo(DayOfWeek.Sunday));
        Assert.That((secondFireTime.Value - firstFireTime.Value).Days, Is.EqualTo(14));
    }

    // ========================================
    // Day Patterns
    // ========================================

    [Test]
    public void Convert_MultiWeekWithDayPattern_CreatesRecurrenceSchedule()
    {
        var spec = new ScheduleSpec
        {
            Interval = 2,
            Unit = IntervalUnit.Weeks,
            DayPattern = DayPattern.Weekdays
        };

        var trigger = _quartzBuilder.Accept(spec).Schedule.Build();

        Assert.That(trigger, Is.InstanceOf<IRecurrenceTrigger>());
        Assert.That(((IRecurrenceTrigger)trigger).RecurrenceRule, Does.Contain("INTERVAL=2").And.Contain("BYDAY=MO,TU,WE,TH,FR"));
    }

    // ========================================
    // Range Operator Tests
    // ========================================

    [Test]
    public void Build_HourRange_CreatesValidTrigger()
    {
        // Arrange - "every hour from 9am to 5pm" in UTC
        var spec = PhraseParsing.Accept("every day between hours 9 and 17") with { TimeZone = DateTimeZone.Utc };

        // Act
        var trigger = TriggerBuilder.Create()
            .WithSchedule(_quartzBuilder.Accept(spec).Schedule)
            .StartAt(DateTimeOffset.UtcNow)
            .Build();

        // Assert - Trigger should fire at 9am, 10am, 11am, ... 5pm UTC
        var nextFireTime = trigger.GetFireTimeAfter(DateTimeOffset.UtcNow);
        Assert.That(nextFireTime, Is.Not.Null);
        Assert.That(nextFireTime!.Value.UtcDateTime.Hour, Is.InRange(9, 17));
    }

    // ========================================
    // Comprehensive Range Support Tests
    // ========================================

    #region Hour Range Tests

    /// <summary>
    /// Tests for hour range support in Quartz cron expressions (6-field format)
    /// Format: second minute hour day month dayOfWeek
    /// Hour ranges: "0 0 9-17 * * ?" = every hour from 9am to 5pm
    /// </summary>

    [Test]
    public void Build_HourRange_CreatesValidTriggerWithCorrectFireTimes()
    {
        // Arrange - "every hour from 9am to 5pm" in UTC
        var spec = new ScheduleSpec
        {
            Interval = 1,
            Unit = IntervalUnit.Hours,
            HourStart = 9,
            HourEnd = 17,
            TimeZone = DateTimeZone.Utc
        };

        // Act - Build trigger
        var builder = new QuartzScheduleBuilder(new FakeClock(Instant.FromUtc(2025, 1, 15, 10, 0)));
        var scheduleBuilder = builder.Accept(spec).Schedule;
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartAt(new DateTimeOffset(2025, 1, 15, 8, 0, 0, TimeSpan.Zero))
            .Build();

        // Assert - Verify fire times are within range
        var fireTime1 = trigger.GetFireTimeAfter(new DateTimeOffset(2025, 1, 15, 8, 30, 0, TimeSpan.Zero));
        var fireTime2 = trigger.GetFireTimeAfter(fireTime1!.Value);
        var fireTime3 = trigger.GetFireTimeAfter(fireTime2!.Value);

        Assert.That(fireTime1, Is.Not.Null, "Should have first fire time");
        Assert.That(fireTime1!.Value.UtcDateTime.Hour, Is.InRange(9, 17),
            $"First fire time hour should be in range 9-17, but was {fireTime1.Value.UtcDateTime.Hour}");

        Assert.That(fireTime2, Is.Not.Null, "Should have second fire time");
        Assert.That(fireTime2!.Value.UtcDateTime.Hour, Is.InRange(9, 17),
            $"Second fire time hour should be in range 9-17, but was {fireTime2.Value.UtcDateTime.Hour}");

        Assert.That(fireTime3, Is.Not.Null, "Should have third fire time");
        Assert.That(fireTime3!.Value.UtcDateTime.Hour, Is.InRange(9, 17),
            $"Third fire time hour should be in range 9-17, but was {fireTime3.Value.UtcDateTime.Hour}");
    }

    #endregion

    #region Minute Range Tests

    /// <summary>
    /// Tests for minute range support in Quartz cron expressions
    /// Minute ranges: "0 0-30 * * * ?" = every minute from :00 to :30 each hour
    /// </summary>

    [Test]
    public void Build_MinuteRange_CreatesValidTriggerWithCorrectFireTimes()
    {
        // Arrange - "every minute from :00 to :30"
        var spec = new ScheduleSpec
        {
            Interval = 1,
            Unit = IntervalUnit.Minutes,
            MinuteStart = 0,
            MinuteEnd = 30,
            TimeZone = DateTimeZone.Utc
        };

        // Act - Build trigger
        var builder = new QuartzScheduleBuilder(new FakeClock(Instant.FromUtc(2025, 1, 15, 10, 0)));
        var scheduleBuilder = builder.Accept(spec).Schedule;
        var trigger = TriggerBuilder.Create()
            .WithSchedule(scheduleBuilder)
            .StartAt(new DateTimeOffset(2025, 1, 15, 10, 0, 0, TimeSpan.Zero))
            .Build();

        // Assert - Verify fire times are within range
        var fireTime1 = trigger.GetFireTimeAfter(new DateTimeOffset(2025, 1, 15, 10, 0, 0, TimeSpan.Zero));
        var fireTime2 = trigger.GetFireTimeAfter(fireTime1!.Value);
        var fireTime3 = trigger.GetFireTimeAfter(fireTime2!.Value);

        Assert.That(fireTime1, Is.Not.Null);
        Assert.That(fireTime1!.Value.Minute, Is.InRange(0, 30),
            $"Fire time minute should be in range 0-30, but was {fireTime1.Value.Minute}");

        Assert.That(fireTime2, Is.Not.Null);
        Assert.That(fireTime2!.Value.Minute, Is.InRange(0, 30),
            $"Fire time minute should be in range 0-30, but was {fireTime2.Value.Minute}");

        Assert.That(fireTime3, Is.Not.Null);
        Assert.That(fireTime3!.Value.Minute, Is.InRange(0, 30),
            $"Fire time minute should be in range 0-30, but was {fireTime3.Value.Minute}");
    }

    #endregion

    #region Day Range Tests

    /// <summary>
    /// Tests for day-of-month range support in Quartz cron expressions
    /// Day ranges: "0 0 0 1-15 * ?" = daily at midnight for days 1-15
    /// </summary>

    #endregion

    #region Combined Range Tests

    /// <summary>
    /// Tests for combinations of minute/hour/day ranges in Quartz cron expressions
    /// </summary>

    #endregion

    #region Edge Case Tests

    /// <summary>
    /// Tests for edge cases: boundary values, single-value ranges, wraparound ranges
    /// </summary>

    #endregion
}
