using HumanCron.Models;
using HumanCron.Parsing;
using HumanCron.Tests.Converters;
using HumanCron.Tests.Matrix;
using NodaTime;
using Quartz;
using Quartz.Extensibility;
using System.Text.RegularExpressions;

namespace HumanCron.Tests.Quartz;

/// <summary>
/// What a Quartz trigger does, as a phrase. What the phrase cannot say must be in a warning or an error.
/// </summary>
[TestFixture]
public partial class QuartzTriggerTextTests
{
    private const string NewYork = "America/New_York";

    private static readonly Instant Now = QuartzConverting.Now;

    private static ITrigger Trigger(IScheduleBuilder schedule, string start = "2027-01-05T12:00:00Z", string? end = null, string? calendar = null)
    {
        var builder = TriggerBuilder.Create().WithSchedule(schedule).StartAt(DateTimeOffset.Parse(start));
        builder = end is null ? builder : builder.EndAt(DateTimeOffset.Parse(end));
        return (calendar is null ? builder : builder.WithCalendarName(calendar)).Build();
    }

    private static TimeZoneInfo Zone(string id) => TimeZoneInfo.FindSystemTimeZoneById(id);

    private static IScheduleBuilder Cron(string cron, string zone = "UTC") => CronScheduleBuilder.Create(cron).InTimeZone(Zone(zone));

    private static IScheduleBuilder Rule(string rule, string zone = "UTC") => RecurrenceScheduleBuilder.Create(rule).InTimeZone(Zone(zone));

    private static IScheduleBuilder Calendar(int interval, IntervalUnit unit, string zone = "UTC", bool keepsHour = false) =>
        CalendarIntervalScheduleBuilder.Create().WithInterval(interval, unit).InTimeZone(Zone(zone)).PreserveHourOfDayAcrossDaylightSavings(keepsHour);

    private static ParseResult<string>.Success Accept(ITrigger trigger, string? reader = null)
    {
        var result = QuartzConverting.Converter().ToNaturalLanguage(trigger, reader is null ? null : DateTimeZoneProviders.Tzdb[reader]);

        Assert.That(result, Is.TypeOf<ParseResult<string>.Success>(), $"{result}");
        return (ParseResult<string>.Success)result;
    }

    private static string Refuse(ITrigger trigger, string? reader = null)
    {
        var result = QuartzConverting.Converter().ToNaturalLanguage(trigger, reader is null ? null : DateTimeZoneProviders.Tzdb[reader]);

        Assert.That(result, Is.TypeOf<ParseResult<string>.Error>(), $"{result}");
        var error = (ParseResult<string>.Error)result;
        Assert.That(error.Reason, Is.EqualTo(ParseErrorReason.NotSupportedByTarget), error.Message);
        return error.Message;
    }

    [TestCase("every 2 weeks on friday at 5pm", "every 2 weeks on friday at 5pm")]
    [TestCase("every 2 weeks on weekdays at 9am", "every 2 weeks on weekdays at 9am")]
    [TestCase("every 2 weeks on monday,thursday at 9am", "every 2 weeks on monday,thursday at 9am")]
    [TestCase("every 10 days", "every 10 days")]
    [TestCase("every 7 days", "every 7 days")]
    [TestCase("every 7 days at 9am", "every 7 days at 9am")]
    [TestCase("every 14 days at 9am", "every 2 weeks at 9am")]
    [TestCase("every 24 months", "every 2 years")]
    [TestCase("every 5 months on last day at 9am", "every 5 months on the last day at 9am")]
    [TestCase("every 5 months on first weekday", null)]
    [TestCase("every 5 months on last weekday at 9am", "every 5 months on the last weekday at 9am")]
    [TestCase("every 5 months on weekday nearest the 1st at hours 9,17", "every 5 months on the weekday nearest the 1st at hours 9,17")]
    [TestCase("every 2 years on april 10 at 9am", "every 2 years on april 10th at 9am")]
    [TestCase("every 2 weeks on monday in january at 9am", "every 2 weeks on monday at 9am in january")]
    [TestCase("every 2 weeks on friday at 9am in year 2027", "every 2 weeks on friday at 9am in year 2027")]
    [TestCase("every 45 minutes", "every 45 minutes")]
    [TestCase("every 45 minutes at 3pm", "every 45 minutes at 3pm")]
    [TestCase("every 90 minutes at 9:10am", "every 90 minutes at 09:10")]
    public void Phrase_ComesBack(string phrase, string? text)
    {
        if (text is null)
        {
            Assert.That(QuartzConverting.ConvertToTrigger(phrase), Is.TypeOf<ParseResult<TriggerBuilder<IJob>>.Error>(), "not a phrase");
            return;
        }

        foreach (var zone in new[] { "UTC", NewYork })
        {
            Assert.That(Accept(QuartzConverting.AcceptTrigger(phrase, zone)).Value, Is.EqualTo(text), zone);
        }
    }

    [Test]
    public void ScheduleThatCountsFromItsStart_NamesTheNextRun()
    {
        var result = Accept(QuartzConverting.AcceptTrigger("every 2 weeks on friday at 5pm", NewYork));

        Assert.That(result.Warnings, Is.EqualTo(new[]
        {
            new ParseWarning(
                ParseWarningKind.StartTimeRequired,
                "This counts from the start of its trigger, which the text does not say. The next run is on January 8, 2027 at 5pm (America/New_York).")
        }));
    }

    [Test]
    public void SkippedDates_AreAWarning() => Assert.That(
        Accept(QuartzConverting.AcceptTrigger("every 5 months on 31")).Warnings.Select(warning => warning.Kind),
        Is.EqualTo(new[] { ParseWarningKind.SkipsDates, ParseWarningKind.StartTimeRequired }));

    [Test]
    public void CronTrigger_HasNoWarningAboutItsStart()
    {
        Assert.That(Accept(Trigger(Cron("0 0 9 * * ?"))).Warnings, Is.Empty);
        Assert.That(Accept(Trigger(Cron("0 0 9 1 1 ?"), start: "2027-06-01T00:00:00Z")).Warnings, Is.Empty, "no run is left out before the start");
    }

    [Test]
    public void StartThatLeavesOutRuns_IsAWarning()
    {
        var result = Accept(Trigger(Cron("0 0 9 * * ?"), start: "2027-03-01T00:00:00Z"));

        Assert.That(result.Value, Is.EqualTo("every day at 9am"));
        Assert.That(result.Warnings, Is.EqualTo(new[]
        {
            new ParseWarning(
                ParseWarningKind.StartTimeRequired, "This trigger starts on March 1, 2027 at 12am (UTC) and does not run before that. The text does not say so.")
        }));
    }

    [Test]
    public void EndTimeOrCalendar_IsAnErrorThatSaysWhatTheTriggerDoes()
    {
        Assert.Multiple(() =>
        {
            Assert.That(
                Refuse(Trigger(Cron("0 0 9 ? * MON"), end: "2027-03-01T00:00:00Z")),
                Is.EqualTo("This trigger ends on March 1, 2027 at 12am (UTC), and no HumanCron phrase says that. Apart from that, it runs every Monday at 9am."));
            Assert.That(
                Refuse(Trigger(Cron("0 0 9 ? * MON"), calendar: "holidays")),
                Is.EqualTo("This trigger leaves out the times in the calendar \"holidays\", and no HumanCron phrase says that. Apart from that, it runs every Monday at 9am."));
            Assert.That(
                Refuse(Trigger(Cron("0 0 9 13 * FRI"), end: "2027-03-01T00:00:00Z")),
                Does.EndWith("No HumanCron phrase says exactly this schedule. It runs at 9am, every Friday and also on the 13th of every month."));
        });
    }

    [Test]
    public void EndTime_KeepsWhatTheWarningsSay() => Assert.That(
        Refuse(Trigger(Rule("FREQ=WEEKLY;INTERVAL=2;BYDAY=FR"), "2027-01-08T17:00:00Z", end: "2027-03-01T00:00:00Z")),
        Does.EndWith("it runs every 2 weeks on Friday at 5pm. This counts from the start of its trigger, which the text does not say. The next run is on January 8, 2027 at 5pm (UTC)."));

    [Test]
    public void Calendar_CanLeaveOutTheNextRun() => Assert.That(
        Refuse(Trigger(Rule("FREQ=WEEKLY;INTERVAL=2;BYDAY=FR"), "2027-01-08T17:00:00Z", calendar: "holidays")),
        Does.EndWith("The next run is on January 8, 2027 at 5pm (UTC), unless the calendar leaves it out."));

    [Test]
    public void EndTimeThatHasPassed_LeavesNoRun() => Assert.That(
        Refuse(Trigger(Rule("FREQ=WEEKLY;INTERVAL=2;BYDAY=FR"), "2026-01-09T17:00:00Z", end: "2026-03-01T00:00:00Z")), Does.EndWith("No run is left."));

    [Test]
    public void CountWithoutAPhrase_NamesTheNextRun() => Assert.That(
        Refuse(Trigger(Rule("FREQ=MONTHLY;INTERVAL=3;BYMONTHDAY=15"), "2027-02-01T17:00:00Z")),
        Is.EqualTo("No HumanCron phrase says exactly this schedule. It runs every 3 months on the 15th of the month at 5pm. The next run is on February 15, 2027 at 5pm (UTC)."));

    /// <summary>
    /// Rules that HumanCron did not write, all of whose parts it understands
    /// </summary>
    [TestCase("FREQ=WEEKLY;INTERVAL=2;BYDAY=FR", "2027-01-08T17:00:00Z", "every 2 weeks on friday at 5pm")]
    [TestCase("RRULE:INTERVAL=2;FREQ=WEEKLY;BYDAY=FR;", "2027-01-08T17:00:00Z", "every 2 weeks on friday at 5pm")]
    [TestCase("freq=weekly;interval=2;byday=fr", "2027-01-08T17:00:00Z", "every 2 weeks on friday at 5pm")]
    [TestCase("FREQ=DAILY;INTERVAL=3", "2027-01-08T17:00:00Z", "every 3 days")]
    [TestCase("FREQ=DAILY;INTERVAL=14", "2027-01-08T17:00:00Z", "every 2 weeks")]
    [TestCase("FREQ=DAILY;BYHOUR=9,17", "2027-01-08T17:00:00Z", "every day at hours 9,17")]
    [TestCase("FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR;BYHOUR=9;BYMINUTE=30;BYSECOND=0", "2027-01-08T17:00:00Z", "every weekday at 09:30")]
    [TestCase("FREQ=MONTHLY;BYMONTHDAY=-1", "2027-01-08T17:00:00Z", "every month on the last day at 5pm")]
    [TestCase("FREQ=MONTHLY;BYDAY=3FR", "2027-01-08T17:00:00Z", "every month on the 3rd friday at 5pm")]
    [TestCase("FREQ=MONTHLY;BYDAY=-1FR", "2027-01-08T17:00:00Z", "every month on the last friday at 5pm")]
    [TestCase("FREQ=MONTHLY;BYDAY=FR", "2027-01-08T17:00:00Z", "every friday at 5pm")]
    [TestCase("FREQ=MONTHLY;BYMONTHDAY=1,2,3,4,5,6,7;BYDAY=MO", "2027-01-08T17:00:00Z", "every month on the 1st monday at 5pm")]
    [TestCase("FREQ=MONTHLY;INTERVAL=5;BYMONTHDAY=15", "2027-01-08T17:00:00Z", "every 5 months on the 15th at 5pm")]
    [TestCase("FREQ=YEARLY;INTERVAL=2;BYMONTH=3;BYDAY=3FR", "2027-01-08T17:00:00Z", "every 2 years on the 3rd friday at 5pm in march")]
    [TestCase("FREQ=YEARLY;BYMONTH=3;BYMONTHDAY=5", "2027-01-08T17:00:00Z", "every year on march 5th at 5pm")]
    [TestCase("FREQ=MONTHLY;BYHOUR=9", "2027-01-08T17:00:00Z", "every month on the 8th at 9am")]
    [TestCase("FREQ=MONTHLY", "2027-01-08T17:00:00Z", "every month on the 8th at 5pm")]
    [TestCase("FREQ=DAILY", "2027-01-08T17:00:00Z", "every day at 5pm")]
    [TestCase("FREQ=WEEKLY", "2027-01-08T17:00:00Z", "every 7 days")]
    [TestCase("FREQ=WEEKLY;INTERVAL=2;BYDAY=FR;BYHOUR=22,23,0,1", "2027-01-08T17:00:00Z", "every 2 weeks on friday at hours 0,1,22,23")]
    [TestCase("FREQ=YEARLY;BYHOUR=9", "2027-01-08T17:00:00Z", "every year on january 8th at 9am")]
    public void ForeignRule_ThatIsUnderstood(string rule, string start, string text) => Assert.That(Accept(Trigger(Rule(rule), start)).Value, Is.EqualTo(text));

    /// <summary>
    /// Quartz ignores some of these parts without a word, so its runs alone would not show that the rule asks for something else
    /// </summary>
    [TestCase("FREQ=DAILY;COUNT=3", "2027-01-08T17:00:00Z", "number of runs")]
    [TestCase("FREQ=DAILY;UNTIL=20270110T170000Z", "2027-01-08T17:00:00Z", "it ends at 20270110T170000Z")]
    [TestCase("FREQ=DAILY;INTERVAL=2;BYWEEKNO=3", "2027-01-08T17:00:00Z", "BYWEEKNO=3")]
    [TestCase("FREQ=DAILY;INTERVAL=2;X=3", "2027-01-08T17:00:00Z", "X=3")]
    [TestCase("FREQ=DAILY;INTERVAL=2;INTERVAL=3", "2027-01-08T17:00:00Z", "INTERVAL=3")]
    [TestCase("FREQ=WEEKLY;INTERVAL=2;BYMONTHDAY=3", "2027-01-08T17:00:00Z", "no words for the days")]
    [TestCase("FREQ=MONTHLY;BYDAY=1MO,3MO", "2027-01-08T17:00:00Z", "no words for the days")]
    [TestCase("FREQ=MONTHLY;BYDAY=FR;BYSETPOS=3", "2027-01-08T17:00:00Z", "no words for the days")]
    [TestCase("FREQ=HOURLY;INTERVAL=5", "2027-01-08T17:00:00Z", "days, weeks, months or years")]
    [TestCase("FREQ=MONTHLY;INTERVAL=3;BYMONTHDAY=15", "2027-02-01T17:00:00Z", "It runs every 3 months on the 15th of the month at 5pm.")]
    [TestCase("FREQ=MONTHLY;INTERVAL=3;BYHOUR=9", "2027-02-08T17:00:00Z", "It runs every 3 months on the 8th of the month at 9am.")]
    [TestCase("FREQ=DAILY;INTERVAL=2;BYMONTHDAY=15;BYHOUR=9;BYMINUTE=0;BYSECOND=0", "2027-01-08T17:00:00Z", "It runs every 2 days at 9am, but only on the 15th of the month.")]
    [TestCase("FREQ=DAILY;INTERVAL=3;BYMONTHDAY=-1;BYHOUR=2", "2027-01-08T17:00:00Z", "It runs every 3 days at 2am, but only on the last day of the month.")]
    [TestCase("FREQ=DAILY;INTERVAL=2;BYMONTHDAY=1,2,3,4,5,6,7;BYDAY=MO", "2027-01-08T17:00:00Z",
        "It runs every 2 days at 5pm, but only on each Monday that falls on the 1st to 7th of the month.")]
    [TestCase("FREQ=YEARLY;INTERVAL=120", "2027-01-08T17:00:00Z", "It runs every 120 years on January 8 at 5pm.")]
    [TestCase("FREQ=YEARLY;INTERVAL=2;BYMONTH=2;BYMONTHDAY=29", "2027-01-08T17:00:00Z", "the days it chooses are never in the time it counts")]
    [TestCase("FREQ=WEEKLY;INTERVAL=2;BYDAY=SU,MO", "2027-01-08T17:00:00Z", "on Monday and Sunday at 5pm, and its weeks start on Monday.")]
    [TestCase("FREQ=WEEKLY;INTERVAL=2;BYDAY=FR", "2027-01-08T17:00:30Z", "at 5:00:30pm")]
    [TestCase("FREQ=MONTHLY;INTERVAL=5;BYMONTHDAY=15,-1", "2027-01-08T17:00:00Z", "the 15th and the last day")]
    public void ForeignRule_ThatIsNot(string rule, string start, string inMessage) => Assert.That(Refuse(Trigger(Rule(rule), start)), Does.Contain(inMessage));

    [Test]
    public void YearLimit_MustAlsoBeTheYearOfTheStart()
    {
        const string rule = "FREQ=WEEKLY;INTERVAL=2;WKST=SU;UNTIL=20281231T235959Z;BYDAY=FR;BYHOUR=17;BYMINUTE=0;BYSECOND=0";

        Assert.That(Accept(Trigger(Rule(rule), "2028-01-07T17:00:00Z")).Value, Is.EqualTo("every 2 weeks on friday at 5pm in year 2028"));
        Assert.That(Refuse(Trigger(Rule(rule), "2027-01-08T17:00:00Z")), Does.Contain("in a way that no HumanCron phrase says"));
    }

    [TestCase(45, IntervalUnit.Minute, "2027-01-01T09:00:00Z", "UTC", "every 45 minutes")]
    [TestCase(45, IntervalUnit.Minute, "2027-01-06T09:00:00Z", "UTC", "every 45 minutes at 9am")]
    [TestCase(45, IntervalUnit.Minute, "2027-02-06T09:00:00Z", "UTC", "every 45 minutes")]
    [TestCase(30, IntervalUnit.Minute, "2027-01-01T09:07:00Z", NewYork, "every hour at minutes 7,37")]
    [TestCase(30, IntervalUnit.Minute, "2027-01-01T09:00:00Z", NewYork, "every 30 minutes")]
    [TestCase(6, IntervalUnit.Hour, "2027-01-01T14:00:00Z", "UTC", "every day at hours 2,8,14,20")]
    [TestCase(36, IntervalUnit.Hour, "2027-01-01T14:00:00Z", NewYork, "every 36 hours")]
    [TestCase(1, IntervalUnit.Day, "2027-01-01T14:00:00Z", "UTC", "every day at 2pm")]
    [TestCase(2, IntervalUnit.Week, "2027-01-01T14:00:00Z", "UTC", "every 2 weeks")]
    [TestCase(1, IntervalUnit.Week, "2027-01-01T14:00:00Z", "UTC", "every friday at 2pm")]
    [TestCase(1, IntervalUnit.Month, "2027-01-15T14:00:00Z", "UTC", "every month on the 15th at 2pm")]
    [TestCase(3, IntervalUnit.Month, "2027-02-15T14:00:00Z", "UTC", "every month on the 15th at 2pm in february,may,august,november")]
    [TestCase(1, IntervalUnit.Year, "2027-04-10T14:00:00Z", "UTC", "every year on april 10th at 2pm")]
    public void CalendarInterval_IsDescribedByItsRuns(int interval, IntervalUnit unit, string start, string zone, string text) =>
        Assert.That(Accept(Trigger(Calendar(interval, unit, zone), start)).Value, Is.EqualTo(text));

    [Test]
    public void CalendarInterval_ThatKeepsItsHour_IsLikeARule()
    {
        Assert.That(Accept(Trigger(Calendar(2, IntervalUnit.Week, NewYork, keepsHour: true), "2027-01-01T14:00:00Z")).Value, Is.EqualTo("every 2 weeks"));
        Assert.That(Accept(Trigger(Calendar(1, IntervalUnit.Month, NewYork, keepsHour: true), "2027-01-15T14:00:00Z")).Value, Is.EqualTo("every month on the 15th at 9am"));
    }

    // Measured: without that option, a calendar interval moves by an hour when the clocks change
    [TestCase(2, IntervalUnit.Week, "2027-01-01T14:00:00Z")]
    [TestCase(1, IntervalUnit.Month, "2027-01-15T14:00:00Z")]
    [TestCase(6, IntervalUnit.Hour, "2027-01-01T14:00:00Z")]
    [TestCase(1, IntervalUnit.Month, "2027-01-31T14:00:00Z")]
    public void CalendarInterval_ThatMoves_IsRefused(int interval, IntervalUnit unit, string start) =>
        Assert.That(Refuse(Trigger(Calendar(interval, unit, NewYork), start)), Does.Contain("no HumanCron phrase says").IgnoreCase);

    /// <summary>
    /// A trigger starts now when nobody says otherwise, which is hardly ever a whole second
    /// </summary>
    [TestCase(1, IntervalUnit.Day, "2027-01-04T17:00:00.5Z", "every day at 5pm")]
    [TestCase(1, IntervalUnit.Day, "2027-01-08T17:00:00.5Z", "every day at 5pm")]
    [TestCase(1, IntervalUnit.Week, "2027-01-01T17:00:00.123Z", "every friday at 5pm")]
    [TestCase(1, IntervalUnit.Month, "2027-01-01T17:00:00.999Z", "every month on the 1st at 5pm")]
    [TestCase(1, IntervalUnit.Year, "2027-01-01T17:00:00.5Z", "every year on january 1st at 5pm")]
    [TestCase(2, IntervalUnit.Week, "2027-01-01T17:00:00.5Z", "every 2 weeks")]
    [TestCase(6, IntervalUnit.Hour, "2027-01-01T17:00:00.5Z", "every day at hours 5,11,17,23")]
    [TestCase(45, IntervalUnit.Minute, "2027-01-06T09:00:00.5Z", "every 45 minutes at 9am")]
    public void StartWithAPartOfASecond_IsDescribed(int interval, IntervalUnit unit, string start, string text)
    {
        Assert.That(Accept(Trigger(Calendar(interval, unit), start)).Value, Is.EqualTo(text));
        Assert.That(Refuse(Trigger(Calendar(1, IntervalUnit.Day), "2027-01-01T17:00:36.5Z")), Does.EndWith("It runs every day at 5:00:36pm."));
    }

    [Test]
    public void StartThatIsTooFarAhead_IsTheReason()
    {
        foreach (var schedule in new[] { Calendar(1, IntervalUnit.Day), Calendar(45, IntervalUnit.Minute), Rule("FREQ=WEEKLY;INTERVAL=2;BYDAY=FR") })
        {
            Assert.That(Refuse(Trigger(schedule, "2200-01-01T00:00:00Z")),
                Is.EqualTo("This trigger starts on January 1, 2200 at 12am (UTC). HumanCron only describes counts that start between 1900 and 2127."));
        }
    }

    [Test]
    public void EndThatNeverComes_IsNone() => Assert.That(
        Accept(TriggerBuilder.Create().WithSchedule(Cron("0 0 9 * * ?", "Asia/Tokyo")).StartAt(Now.ToDateTimeOffset()).EndAt(DateTimeOffset.MaxValue).Build()).Value,
        Is.EqualTo("every day at 9am"));

    [Test]
    [ByHand]
    public void ExtremeStartsAndEnds_NeverThrow()
    {
        var calendars = from unit in Enum.GetValues<IntervalUnit>().Where(unit => unit != IntervalUnit.Millisecond)
            from interval in new[] { 1, 2, 45 }
            from zone in new[] { "UTC", NewYork, "Asia/Tokyo" }
            select Calendar(interval, unit, zone);
        IScheduleBuilder[] schedules =
        [
            .. calendars, Cron("0 0 9 * * ?", "Asia/Tokyo"), Cron("0 0 9 29 2 ?", NewYork), Rule("FREQ=WEEKLY;INTERVAL=2;BYDAY=FR", "Asia/Tokyo"), Rule("FREQ=YEARLY;INTERVAL=3", NewYork)
        ];
        DateTimeOffset[] moments =
        [
            DateTimeOffset.MinValue, DateTimeOffset.MinValue.AddDays(1), new(1899, 12, 31, 23, 59, 59, TimeSpan.Zero), new(2126, 12, 31, 0, 0, 0, TimeSpan.Zero),
            new(2200, 1, 1, 0, 0, 0, TimeSpan.Zero), DateTimeOffset.MaxValue.AddDays(-1), DateTimeOffset.MaxValue
        ];
        var described = 0;
        Parallel.ForEach(schedules, schedule =>
        {
            foreach (var start in moments)
            {
                foreach (var end in moments.Cast<DateTimeOffset?>().Append(null))
                {
                    ITrigger trigger;
                    try
                    {
                        var builder = TriggerBuilder.Create().WithSchedule(schedule).StartAt(start);
                        trigger = (end is { } last ? builder.EndAt(last) : builder).Build();
                    }
                    catch (Exception)
                    {
                        continue; // Quartz itself refuses it
                    }

                    foreach (var reader in new[] { null, "Pacific/Kiritimati", "Pacific/Niue", NewYork })
                    {
                        Assert.DoesNotThrow(
                            () => QuartzConverting.Converter().ToNaturalLanguage(trigger, reader is null ? null : DateTimeZoneProviders.Tzdb[reader]), $"{start} {end} {reader}");
                        Interlocked.Increment(ref described);
                    }
                }
            }
        });

        Assert.That(described, Is.GreaterThan(1000));
    }

    /// <summary>
    /// From February 29, every 10 years. Quartz uses February 28, 2038, which "every 10 years on february 29th" does not say.
    /// </summary>
    [TestCase("UTC")]
    [TestCase(NewYork)]
    public void CountThatLeavesItsDateLater_IsRefused(string zone) =>
        Assert.That(Refuse(Trigger(Rule("FREQ=YEARLY;INTERVAL=10;BYHOUR=9", zone), "2028-02-29T12:00:00Z")), Does.Contain("in a way that no HumanCron phrase says"));

    /// <summary>
    /// What an error says about a rule that counts, against the runs of its trigger. Times without a zone are those of the reader, so a sentence in any other
    /// time must name its zone.
    /// </summary>
    [TestCase("UTC", null)]
    [TestCase(NewYork, null)]
    [TestCase(NewYork, "UTC")]
    [TestCase(NewYork, "Asia/Tokyo")]
    [TestCase("America/Phoenix", "UTC")]
    [TestCase("Asia/Kolkata", "America/Phoenix")]
    [ByHand]
    public void SentenceAboutARule_IsTrue(string zone, string? reader)
    {
        string[] counts = ["DAILY;INTERVAL=2", "DAILY;INTERVAL=3", "WEEKLY;INTERVAL=2", "WEEKLY;INTERVAL=3", "MONTHLY;INTERVAL=2", "MONTHLY;INTERVAL=5", "YEARLY;INTERVAL=2", "YEARLY;INTERVAL=3"];
        string[] months = ["", ";BYMONTH=3", ";BYMONTH=1,2,7"];
        string[] days =
        [
            "", ";BYMONTHDAY=15", ";BYMONTHDAY=31", ";BYMONTHDAY=1,15", ";BYMONTHDAY=-1", ";BYMONTHDAY=-3", ";BYMONTHDAY=15,-1", ";BYDAY=MO", ";BYDAY=MO,WE,FR",
            ";BYDAY=MO,TU,WE,TH,FR", ";BYDAY=3FR", ";BYDAY=-1MO", ";BYMONTHDAY=1,2,3,4,5,6,7;BYDAY=MO", ";BYMONTHDAY=10,11,12,13,14;BYDAY=SA,SU",
            ";BYDAY=SA,SU", ";WKST=SU;BYDAY=SA,SU", ";BYDAY=SU,WE", ";WKST=SU;BYDAY=SU,WE", ";BYDAY=SU,MO", ";WKST=SU;BYDAY=FR,SA,SU,MO", ";WKST=WE;BYDAY=TU,TH"
        ];
        string[] times = [";BYHOUR=9;BYMINUTE=0;BYSECOND=0", ";BYHOUR=9,17;BYMINUTE=30;BYSECOND=0", ";BYHOUR=9;BYMINUTE=0;BYSECOND=30", ";BYHOUR=0,1,2,3,4,5,6,22,23;BYMINUTE=0;BYSECOND=0"];
        var timeZone = DateTimeZoneProviders.Tzdb[zone];
        var readerZone = reader is null ? null : DateTimeZoneProviders.Tzdb[reader];
        var checkedSentences = 0;
        // From the end of 2037 on, .NET moves the clocks of New York by mistake, and Quartz with them
        var comparedUntil = Instant.FromUtc(zone == NewYork ? 2036 : 2050, 1, 1, 0, 0);

        var faults = (from count in counts
            from month in months
            from day in days
            from time in times
            where zone != NewYork || !time.Contains("0,1,2,3") // New York skips 2am once a year
            select $"FREQ={count}{month}{day}{time}").AsParallel().Select(rule =>
        {
            var trigger = Trigger(Rule(rule, zone), "2027-01-06T00:00:00Z");
            if (QuartzConverting.Converter().ToNaturalLanguage(trigger, readerZone) is not ParseResult<string>.Error error ||
                RunsInASentence().Match(error.Message) is not { Success: true } sentence)
            {
                return null;
            }

            Interlocked.Increment(ref checkedSentences);
            var saidZone = sentence.Groups["zone"].Success ? DateTimeZoneProviders.Tzdb[sentence.Groups["zone"].Value] : readerZone ?? timeZone;
            var moments = QuartzConverting.Runs((IOperableTrigger)trigger).Take(40).Where(run => run < comparedUntil).ToList();
            var runs = moments.Select(run => run.InZone(saidZone).LocalDateTime).ToList();
            if (runs.Count == 0)
            {
                // The first run is after the clocks of New York stop being right. The other zones check these rules.
                Interlocked.Decrement(ref checkedSentences);
                return null;
            }

            DayOfWeek? weekStart = sentence.Groups["week"].Success ? Enum.Parse<DayOfWeek>(sentence.Groups["week"].Value) : null;
            var said = HumanCron.Tests.Cron.SentenceRuns.ReadCounted(sentence.Groups["runs"].Value, runs[0].Date.ToDateOnly(), weekStart);
            var expected = said.Dates.SelectMany(date => said.Times.Select(at => LocalDate.FromDateOnly(date) + LocalTime.FromTimeOnly(at)))
                .Where(run => run >= runs[0]).Take(runs.Count);

            return !expected.SequenceEqual(runs) ? $"{rule}: {error.Message}"
                : !error.Message.Contains($"({(readerZone ?? timeZone).Id})") ? $"{rule}: the next run is not in the time of the reader: {error.Message}"
                : null;
        }).OfType<string>().ToList();

        TestContext.Out.WriteLine($"{checkedSentences} sentences");
        Assert.That(faults, Is.Empty);
        Assert.That(checkedSentences, Is.GreaterThan(200));
    }

    [GeneratedRegex(@"(?:In the time of (?<zone>\S+), it runs|It runs) (?<runs>.+?)(?:, and its weeks start on (?<week>\w+))?\. (?:The next run is on|No run is left)")]
    private static partial Regex RunsInASentence();

    [TestCase("FREQ=WEEKLY;INTERVAL=2;WKST=SU;BYDAY=SA,SU;BYHOUR=9;BYMINUTE=0;BYSECOND=0", "every 2 weeks on Sunday and Saturday at 9am, and its weeks start on Sunday. The next run is on January 9, 2027 at 2pm (UTC).")]
    [TestCase("FREQ=WEEKLY;INTERVAL=2;WKST=SU;BYDAY=SU,WE;BYHOUR=9;BYMINUTE=0;BYSECOND=0", "every 2 weeks on Sunday and Wednesday at 9am, and its weeks start on Sunday. The next run is on January 6, 2027 at 2pm (UTC).")]
    [TestCase("FREQ=YEARLY;INTERVAL=97;BYMONTH=2;BYMONTHDAY=29;BYHOUR=9;BYMINUTE=0;BYSECOND=0", "every 97 years on February 29 at 9am, where that day exists. The next run is on February 29, 2028 at 2pm (UTC).")]
    [TestCase("FREQ=YEARLY;INTERVAL=75;BYMONTH=2;BYMONTHDAY=29;BYHOUR=9;BYMINUTE=0;BYSECOND=0", "every 75 years on February 29 at 9am, where that day exists. The next run is on February 29, 2028 at 2pm (UTC).")]
    public void Reader_IsToldInWhichTimeTheSentenceIs(string rule, string sentence)
    {
        var message = Refuse(Trigger(Rule(rule, NewYork), rule.Contains("=29") ? "2028-01-05T12:00:00Z" : "2027-01-05T12:00:00Z"), "UTC");

        Assert.That(message, Is.EqualTo($"No HumanCron phrase says exactly when this runs in the time of UTC. In the time of America/New_York, it runs {sentence}"));
    }

    /// <summary>
    /// A second run within the years that Quartz plans ahead is enough for a phrase, which is then in the time of the reader
    /// </summary>
    [Test]
    public void Reader_GetsAPhraseForARuleThatRunsTwice() => Assert.That(
        Accept(Trigger(Rule("FREQ=YEARLY;INTERVAL=95;BYMONTH=2;BYMONTHDAY=10;BYHOUR=9;BYMINUTE=0;BYSECOND=0", NewYork), "2027-01-05T12:00:00Z"), "UTC").Value,
        Is.EqualTo("every 95 years on february 10th at 2pm"));

    [Test]
    public void OtherTriggers_AreRefused()
    {
        Assert.That(Refuse(Trigger(SimpleScheduleBuilder.Create().WithInterval(TimeSpan.FromHours(1)).RepeatForever())), Does.Contain("another kind of trigger"));
        Assert.That(QuartzConverting.Converter().ToNaturalLanguage((ITrigger)null!), Is.EqualTo(new ParseResult<string>.Error("Trigger cannot be null", ParseErrorReason.NotUnderstood)));
    }

    [TestCase("every 2 weeks on friday at 5pm", "every 2 weeks on friday at 5pm")]
    [TestCase("every 45 minutes", "every 45 minutes")]
    [TestCase("every month on last day at 9am", "every month on the last day at 9am")]
    [TestCase("every 2 weeks", "every 2 weeks")]
    public void ScheduleWithoutATrigger_HasTheSamePhrase(string phrase, string text)
    {
        var result = QuartzConverting.Converter().ToNaturalLanguage(QuartzConverting.Accept(phrase).Value) as ParseResult<string>.Success;

        Assert.That(result?.Value, Is.EqualTo(text));
        Assert.That(result?.Warnings, Is.Empty);
    }

    [Test]
    public void ScheduleWithoutATrigger_SaysWhatDependsOnTheStart()
    {
        var converter = QuartzConverting.Converter();
        var laterYear = (ParseResult<string>.Success)converter.ToNaturalLanguage(QuartzConverting.Accept("every 2 weeks on friday at 9am in year 2028").Value);

        Assert.Multiple(() =>
        {
            Assert.That(laterYear.Value, Is.EqualTo("every 2 weeks on friday at 9am in year 2028"));
            Assert.That(laterYear.Warnings.Single().Message, Does.StartWith("The schedule itself only ends with the year 2028."));
            Assert.That(
                converter.ToNaturalLanguage(Calendar(1, IntervalUnit.Month)),
                Is.EqualTo(new ParseResult<string>.Error(
                    "This runs every month, counted from the start of its trigger. No HumanCron phrase says that without knowing the start.",
                    ParseErrorReason.NotSupportedByTarget)));
            Assert.That(converter.ToNaturalLanguage(Rule("FREQ=WEEKLY;INTERVAL=2;BYDAY=FR")), Is.TypeOf<ParseResult<string>.Error>());
        });
    }

    [TestCase("every monday at 9am", NewYork, "UTC", "every monday at 2pm")]
    [TestCase("every 2 weeks on friday at 5pm", NewYork, "UTC", "every 2 weeks on friday at 10pm")]
    [TestCase("every 2 weeks on friday at 10pm", NewYork, "UTC", "every 2 weeks on saturday at 3am")]
    [TestCase("every 2 weeks on saturday at 10pm", NewYork, "UTC", "every 2 weeks on sunday at 3am")]
    [TestCase("every 10 days at 10pm", NewYork, "UTC", "every 10 days at 3am")]
    [TestCase("every 45 minutes at 3pm", "UTC", NewYork, "every 45 minutes at 10am")]
    public void Reader_SeesTheirOwnTime(string phrase, string zone, string reader, string text) =>
        Assert.That(Accept(QuartzConverting.AcceptTrigger(phrase, zone), reader).Value, Is.EqualTo(text));

    [Test]
    public void Reader_IsWarnedAboutClockChanges()
    {
        var result = Accept(QuartzConverting.AcceptTrigger("every 2 weeks on friday at 5pm", NewYork), "UTC");

        Assert.That(result.Warnings.Select(warning => warning.Kind), Is.EqualTo(new[] { ParseWarningKind.ClockChange, ParseWarningKind.StartTimeRequired }));
        Assert.That(result.Warnings[0].Message, Is.EqualTo(
            "The time difference between UTC and America/New_York changes. From March 14, 2027 to November 7, 2027 this will run at 9pm instead of 10pm."));
        Assert.That(result.Warnings[1].Message, Does.Contain("January 8, 2027 at 10pm (UTC)"));
    }

    // Sunday 10pm in New York is Monday of the next week, but Saturday stays in the week of Friday
    [TestCase("every 2 weeks on friday,sunday at 10pm")]
    [TestCase("every 2 weeks on friday at hours 9,22")]
    [TestCase("every 5 months on 3rd friday at 10pm")]
    public void Reader_IsToldWhenNoPhraseSaysIt(string phrase) => Assert.That(
        Refuse(QuartzConverting.AcceptTrigger(phrase, NewYork), "UTC"),
        Does.StartWith("No HumanCron phrase says exactly when this runs in the time of UTC. In the time of America/New_York, it runs every "));

    /// <summary>
    /// Random phrases at random moments in zones with clock changes: the phrase of their trigger leads to the same runs
    /// </summary>
    [Test]
    [ByHand]
    public void RandomPhrase_ComesBackWithTheSameRuns()
    {
        string[] zones = [NewYork, "America/Phoenix", "Asia/Kolkata", "Australia/Lord_Howe", "America/Santiago"];
        var random = new Random(2027);
        var cases = Enumerable.Range(0, 2000)
            .Select(_ => (Phrase: RandomPhrase.Create(random).Text, Zone: zones[random.Next(zones.Length)], Now: Now + NodaTime.Duration.FromMinutes(random.Next(500_000)))).ToList();

        var faults = cases.AsParallel().Select(one =>
        {
            if (QuartzConverting.ConvertToTrigger(one.Phrase, one.Zone, now: one.Now) is not ParseResult<TriggerBuilder<IJob>>.Success)
            {
                return null;
            }

            var trigger = QuartzConverting.AcceptTrigger(one.Phrase, one.Zone, one.Now);
            var text = QuartzConverting.Converter(one.Now).ToNaturalLanguage(trigger);
            if (text is not ParseResult<string>.Success(var phrase))
            {
                return $"{one}: {text}";
            }

            var back = QuartzConverting.AcceptTrigger(phrase, one.Zone, one.Now);
            return QuartzConverting.Runs(trigger).Take(40).SequenceEqual(QuartzConverting.Runs(back).Take(40)) ? null : $"{one}: {phrase}";
        }).OfType<string>().ToList();

        Assert.That(faults, Is.Empty);
    }

    /// <summary>
    /// Triggers of relaxed mode: a phrase with the same runs, or an error, never something else
    /// </summary>
    [Test]
    [ByHand]
    public void RelaxedTrigger_HasAPhraseWithTheSameRunsOrNone()
    {
        var phrases = PhraseCombinations.Intervals.SelectMany(PhraseCombinations.StartingWith).Distinct()
            .Where((_, index) => index % 7 == 0).AsParallel()
            .Where(phrase => PhraseIsValid(phrase) && QuartzConverting.Convert(phrase) is ParseResult<IScheduleBuilder>.Error).ToList();
        var refused = 0;

        var faults = phrases.AsParallel().Select(phrase =>
        {
            var trigger = QuartzConverting.AcceptTrigger(phrase, mode: TranslationMode.Relaxed);
            if (QuartzConverting.Converter().ToNaturalLanguage(trigger) is not ParseResult<string>.Success(var text))
            {
                Interlocked.Increment(ref refused);
                return null;
            }

            var back = QuartzConverting.AcceptTrigger(text);
            return QuartzConverting.Runs(trigger).Take(20).SequenceEqual(QuartzConverting.Runs(back).Take(20)) ? null : $"{phrase}: {text}";
        }).OfType<string>().ToList();

        TestContext.Out.WriteLine($"{phrases.Count} relaxed triggers, {refused} without a phrase");
        Assert.That(faults, Is.Empty);
        Assert.That(refused, Is.LessThan(phrases.Count / 2));
    }

    private static bool PhraseIsValid(string phrase) => QuartzConverting.Convert(phrase, mode: TranslationMode.Relaxed) is ParseResult<IScheduleBuilder>.Success;

    [Test]
    [ByHand]
    public void RandomRule_NeverThrows()
    {
        string[] parts =
        [
            "FREQ=DAILY", "FREQ=WEEKLY", "FREQ=MONTHLY", "FREQ=YEARLY", "INTERVAL=2", "INTERVAL=12", "INTERVAL=99999", "WKST=MO", "WKST=SU", "UNTIL=20271231T235959Z", "UNTIL=x",
            "COUNT=2", "BYMONTH=2", "BYMONTH=13", "BYMONTHDAY=31", "BYMONTHDAY=-1", "BYMONTHDAY=0", "BYDAY=FR", "BYDAY=5FR", "BYDAY=XX", "BYDAY=", "BYHOUR=9", "BYHOUR=9,,5",
            "BYMINUTE=30", "BYSECOND=0", "BYSETPOS=1", "BYSETPOS=-1", "BYSETPOS=", "=", "X"
        ];
        var random = new Random(99);
        var described = 0;

        foreach (var rule in Enumerable.Range(0, 3000).Select(_ => string.Join(';', random.GetItems(parts, random.Next(1, 7)))).Distinct())
        {
            ITrigger trigger;
            try
            {
                trigger = Trigger(Rule(rule));
            }
            catch (Exception)
            {
                continue; // Quartz itself refuses it
            }

            Assert.DoesNotThrow(() => QuartzConverting.Converter().ToNaturalLanguage(trigger), rule);
            Assert.DoesNotThrow(() => QuartzConverting.Converter().ToNaturalLanguage(trigger, DateTimeZoneProviders.Tzdb[NewYork]), rule);
            described++;
        }

        Assert.That(described, Is.GreaterThan(100));
    }
}
