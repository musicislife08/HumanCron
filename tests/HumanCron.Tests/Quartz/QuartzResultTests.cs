using HumanCron.Builders;
using HumanCron.Models;
using HumanCron.Parsing;
using HumanCron.Quartz.Extensions;
using HumanCron.Tests.Converters;
using NodaTime;
using Quartz;
using Quartz.Extensibility;

namespace HumanCron.Tests.Quartz;

/// <summary>
/// What comes with a Quartz schedule besides its fire times: the start time, warnings and the misfire policy
/// </summary>
[TestFixture]
public class QuartzResultTests
{
    private static readonly string[] OnePhraseForEachForm = ["every day at 9am", "every 2 weeks on friday", "every 45 minutes"];

    private static IReadOnlyList<ParseWarning> TriggerWarnings(string phrase) =>
        ((ParseResult<TriggerBuilder<IJob>>.Success)QuartzConverting.ConvertToTrigger(phrase, "America/New_York")).Warnings;

    [Test]
    public void ScheduleAlone_SaysThatItNeedsAStartTime()
    {
        var result = QuartzConverting.Accept("every 2 weeks on friday at 5pm", "America/New_York");

        Assert.That(result.Value, Is.TypeOf<RecurrenceScheduleBuilder>());
        Assert.That(result.Warnings, Is.EqualTo(new[]
        {
            new ParseWarning(
                ParseWarningKind.StartTimeRequired,
                "This schedule starts counting on January 8, 2027 at 5pm (America/New_York), and it cannot hold that start time itself. " +
                "Without that start time it can run on other dates, or fail. CreateTriggerBuilder creates a trigger that starts then. Otherwise, set the start time of your trigger.")
        }));
    }

    [TestCase("every 2 weeks on friday")]
    [TestCase("every 2 weeks at 9am")]
    [TestCase("every 45 minutes at 9am")]
    [TestCase("every 2 days in year 2028")]
    public void StartTimeWarning_IsOnlyForTheScheduleAlone(string phrase)
    {
        Assert.That(QuartzConverting.NeedsStartTime(QuartzConverting.Accept(phrase)), Is.True);
        Assert.That(TriggerWarnings(phrase), Is.Empty);
    }

    [TestCase("every 2 weeks")]
    [TestCase("every 10 days")]
    [TestCase("every 5 months")]
    [TestCase("every 2 years")]
    [TestCase("every 45 minutes")]
    [TestCase("every month on the 15th at 9am")]
    public void PhraseWithoutADayOrTime_SetsNoStartTime(string phrase)
    {
        Assert.That(QuartzConverting.Accept(phrase).Warnings, Is.Empty);

        var before = DateTimeOffset.UtcNow.AddSeconds(-1);
        var trigger = ((ParseResult<TriggerBuilder<IJob>>.Success)QuartzConverting.ConvertToTrigger(phrase)).Value.Build();

        // Quartz's own default, the real time and not the clock of the converter
        Assert.That(trigger.StartTimeUtc, Is.InRange(before, DateTimeOffset.UtcNow));
    }

    /// <summary>The phrase, the clock and the zone decide the start, never the zone of the machine</summary>
    [TestCase("America/New_York", "2027-01-05T14:00Z")]
    [TestCase("America/Phoenix", "2027-01-05T16:00Z")]
    [TestCase("Asia/Tokyo", "2027-01-06T00:00Z")]
    public void Start_IsInTheZoneOfTheUser(string zone, string expected) => Assert.That(
        QuartzConverting.AcceptTrigger("every 2 weeks at 9am", zone).StartTimeUtc, Is.EqualTo(DateTimeOffset.Parse(expected)));

    [Test]
    public void MisfireInstructions_HaveTheSameNamesAndValues()
    {
        var cron = Values<CronTriggerMisfireInstruction>();

        Assert.That(Values<RecurrenceTriggerMisfireInstruction>(), Is.EqualTo(cron));
        Assert.That(Values<CalendarIntervalTriggerMisfireInstruction>(), Is.EqualTo(cron));

        static Dictionary<string, int> Values<T>() where T : struct, Enum =>
            Enum.GetValues<T>().ToDictionary(value => value.ToString(), value => System.Convert.ToInt32(value));
    }

    [Test]
    public void MisfireInstruction_ReachesEveryForm(
        [ValueSource(nameof(OnePhraseForEachForm))] string phrase, [Values] CronTriggerMisfireInstruction instruction)
    {
        var options = new ScheduleParserOptions { TimeZone = DateTimeZone.Utc };
        var converter = QuartzConverting.Converter();
        var schedule = ((ParseResult<IScheduleBuilder>.Success)converter.ToQuartzSchedule(phrase, options, instruction)).Value;
        var trigger = ((ParseResult<TriggerBuilder<IJob>>.Success)converter.CreateTriggerBuilder(phrase, options, instruction)).Value;

        Assert.That(((IOperableTrigger)schedule.Build()).MisfireInstructionCode, Is.EqualTo((int)instruction));
        Assert.That(trigger.Build().MisfireInstructionCode, Is.EqualTo((int)instruction));
    }

    [Test]
    public void EachForm_HasItsOwnTrigger() => Assert.That(
        OnePhraseForEachForm.Select(phrase => QuartzConverting.Accept(phrase).Value.GetType()),
        Is.EqualTo(new[] { typeof(CronScheduleBuilder), typeof(RecurrenceScheduleBuilder), typeof(CalendarIntervalScheduleBuilder) }));

    [TestCase("every 2 weeks on friday")]
    [TestCase("every 5 months on last day at 9am")]
    [TestCase("every 2 weeks")]
    public void RecurrenceRuleToText_IsAClearErrorUntilItCanBeRead(string phrase)
    {
        var result = QuartzConverting.Converter().ToNaturalLanguage(QuartzConverting.Accept(phrase).Value);

        Assert.That(result, Is.EqualTo(new ParseResult<string>.Error(
            "This Quartz schedule uses a recurrence rule, which cannot be described in words yet.", ParseErrorReason.NotSupportedByTarget)));
    }

    [Test]
    public void FluentBuilder_BuildsTheSameScheduleAndStart()
    {
        var zone = DateTimeZoneProviders.Tzdb["America/New_York"];
        var builder = Schedule.Every(2).Weeks().On(DayOfWeek.Friday).At(new TimeOnly(17, 0)).InTimeZone(zone);

        Assert.That(builder.ToQuartzSchedule(), Is.TypeOf<RecurrenceScheduleBuilder>());
        Assert.That(
            builder.CalculateQuartzStartTime(QuartzConverting.Now.ToDateTimeOffset()),
            Is.EqualTo(new DateTimeOffset(2027, 1, 8, 17, 0, 0, TimeSpan.FromHours(-5))));
        Assert.That(Schedule.Every(1).Day().ToQuartzSchedule(), Is.TypeOf<CronScheduleBuilder>());
        Assert.That(Schedule.Every(1).Day().CalculateQuartzStartTime(), Is.Null);
    }

    /// <summary>The parser refuses such numbers, but the fluent builder does not</summary>
    [Test]
    public void FluentBuilder_HugeInterval_IsRefused() => Assert.Multiple(() =>
    {
        ScheduleBuilder[] builders =
        [
            Schedule.Every(int.MaxValue).Hours(), Schedule.Every(int.MaxValue).Days().AtNoon(), Schedule.Every(int.MaxValue).Weeks().OnMonday(),
            Schedule.Every(int.MaxValue).Months().OnDayOfMonth(15), Schedule.Every(int.MaxValue).Years()
        ];
        foreach (var builder in builders)
        {
            Assert.That(builder.ToQuartzSchedule, Throws.TypeOf<NotSupportedException>().With.Message.Contains("only once"));
        }
    });

    [Test]
    public void FluentBuilder_ThrowsWithTheReasonWhenQuartzCannotRunIt()
    {
        var builder = Schedule.Every(45).Minutes().On(DayOfWeek.Monday);

        Assert.That(builder.ToQuartzSchedule, Throws.TypeOf<NotSupportedException>().With.Message.Contains("on monday"));
        Assert.That(() => builder.CalculateQuartzStartTime(), Throws.TypeOf<NotSupportedException>().With.Message.Contains("on monday"));
    }
}
