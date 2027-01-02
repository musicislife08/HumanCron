using HumanCron.Models;
using HumanCron.Parsing;
using HumanCron.Tests.Converters;
using NodaTime;
using Quartz;

namespace HumanCron.Tests.Quartz;

/// <summary>
/// Intervals of several weeks count weeks from Monday, as Quartz does by itself. Only when a phrase names Sunday and the Monday after it, its days are one
/// stretch that would be split. Then the week starts on the first day of that stretch.
/// </summary>
[TestFixture]
public class QuartzWeekendTests
{
    private const string NewYork = "America/New_York";
    private const string Phoenix = "America/Phoenix";

    private static string Rule(string phrase, TranslationMode mode = TranslationMode.Strict) =>
        ((IRecurrenceTrigger)QuartzConverting.AcceptTrigger(phrase, NewYork, mode: mode)).RecurrenceRule!;

    [TestCase("every 2 weeks on weekends at 9am", "BYDAY=SU,SA")]
    [TestCase("every 2 weeks on saturday,sunday at 9am", "BYDAY=SU,SA")]
    [TestCase("every 2 weeks on sunday,saturday at 9am", "BYDAY=SU,SA")]
    [TestCase("every 2 weeks on saturday-sunday at 9am", "BYDAY=SU,SA")]
    [TestCase("every 14 days on weekends at 9am", "BYDAY=SU,SA")]
    [TestCase("every 2 weeks on friday,saturday,sunday at 9am", "BYDAY=SU,FR,SA")]
    [TestCase("every 2 weeks on thursday-sunday at 9am", "BYDAY=SU,TH,FR,SA")]
    [TestCase("every 2 weeks on friday,sunday at 9am", "BYDAY=SU,FR")]
    [TestCase("every 2 weeks on saturday,sunday,wednesday at 9am", "BYDAY=SU,WE,SA")]
    [TestCase("every 2 weeks on weekdays at 9am", "BYDAY=MO,TU,WE,TH,FR")]
    [TestCase("every 2 weeks on monday,saturday at 9am", "BYDAY=MO,SA")]
    [TestCase("every 2 weeks on sunday at 9am", "BYDAY=SU")]
    // All seven days are one week
    [TestCase("every 2 weeks on sunday-saturday at 9am", "BYDAY=SU,MO,TU,WE,TH,FR,SA")]
    // Sunday and Monday in one row
    [TestCase("every 2 weeks on friday-monday at 9am", "WKST=FR;BYDAY=SU,MO,FR,SA")]
    [TestCase("every 2 weeks on saturday,sunday,monday at 9am", "WKST=SA;BYDAY=SU,MO,SA")]
    [TestCase("every 2 weeks on thursday-tuesday at 9am", "WKST=TH;BYDAY=SU,MO,TU,TH,FR,SA")]
    [TestCase("every 2 weeks on sunday,monday at 9am", "WKST=SU;BYDAY=SU,MO")]
    [TestCase("every 2 weeks on sunday-tuesday at 9am", "WKST=SU;BYDAY=SU,MO,TU")]
    [TestCase("every 2 weeks on sunday,monday,friday at 9am", "WKST=SU;BYDAY=SU,MO,FR")]
    public void WeekStartsOnMondayOrWithTheRow(string phrase, string parts)
    {
        var expected = $"FREQ=WEEKLY;INTERVAL=2;{parts};BYHOUR=9;BYMINUTE=0;BYSECOND=0";

        Assert.That(Rule(phrase), Is.EqualTo(expected));
        Assert.That(Rule(phrase, TranslationMode.Relaxed), Is.EqualTo(expected));
    }

    /// <summary>
    /// Created on Tuesday, January 5, 2027 at noon. The dates are worked out on a calendar.
    /// </summary>
    [TestCase("every 2 weeks on friday,sunday at 9am", "1-8 1-10 1-22 1-24")]
    [TestCase("every 2 weeks on wednesday,saturday,sunday at 9am", "1-6 1-9 1-10 1-20 1-23 1-24")]
    [TestCase("every 2 weeks on weekends at 9am", "1-9 1-10 1-23 1-24")]
    [TestCase("every 2 weeks on friday-monday at 9am", "1-8 1-9 1-10 1-11 1-22")]
    [TestCase("every 2 weeks on monday,thursday at 9am", "1-7 1-18 1-21 2-1 2-4")]
    [TestCase("every 2 weeks on sunday,monday at 9am", "1-10 1-11 1-24 1-25")]
    public void Dates_AreThoseOfTheCalendar(string phrase, string dates)
    {
        foreach (var mode in Enum.GetValues<TranslationMode>())
        {
            var expected = dates.Split(' ').Select(date => new LocalDateTime(2027, date[0] - '0', int.Parse(date[2..]), 9, 0)).ToList();
            Assert.That(QuartzConverting.LocalRuns(QuartzConverting.AcceptTrigger(phrase, mode: mode), "UTC", expected.Count), Is.EqualTo(expected), $"{mode}");
        }
    }

    /// <summary>
    /// The reason that a rule needs no WKST for Monday: Quartz counts from Monday without one, as RFC 5545 says
    /// </summary>
    [Test]
    public void Quartz_CountsFromMondayByItself()
    {
        string[] names = ["SU", "MO", "TU", "WE", "TH", "FR", "SA"];
        foreach (var days in Enumerable.Range(1, 127).Select(mask => string.Join(',', names.Where((_, index) => (mask >> index & 1) == 1))))
        {
            foreach (var start in Enumerable.Range(3, 7).Select(day => new DateTimeOffset(2027, 1, day, 9, 0, 0, TimeSpan.Zero)))
            {
                Assert.That(Runs(""), Is.EqualTo(Runs(";WKST=MO")), $"{days} from {start}");

                List<Instant> Runs(string weekStart) => QuartzConverting.Runs((global::Quartz.Extensibility.IOperableTrigger)TriggerBuilder.Create()
                    .WithSchedule(RecurrenceScheduleBuilder.Create($"FREQ=WEEKLY;INTERVAL=2{weekStart};BYDAY={days}").InTimeZone(TimeZoneInfo.Utc)).StartAt(start).Build()).Take(20).ToList();
            }
        }
    }

    [Test]
    public void EveryWeek_StaysCron()
    {
        Assert.That(((ICronTrigger)QuartzConverting.AcceptTrigger("every week")).CronExpressionString, Is.EqualTo("0 0 0 ? * SUN"));
        Assert.That(((ICronTrigger)QuartzConverting.AcceptTrigger("every week on weekends at 9am")).CronExpressionString, Is.EqualTo("0 0 9 ? * SUN,SAT"));
    }

    /// <summary>
    /// The first run is the next day of the row, also in the middle of it. After that, the whole row comes every 2 or 3 weeks.
    /// </summary>
    [Test]
    public void EachStart_KeepsTheRowTogether([Values(NewYork, Phoenix)] string zone, [Values(0, 1, 2, 3, 4, 5, 6)] int day, [Values(2, 3)] int interval)
    {
        (string Days, int First, int Length)[] rows =
            [("weekends", 6, 2), ("friday-monday", 5, 4), ("thursday-sunday", 4, 4), ("saturday-thursday", 6, 6), ("sunday-tuesday", 0, 3), ("weekdays", 1, 5)];
        var local = new LocalDate(2027, 1, 3).PlusDays(day).At(new LocalTime(12, 0)); // from a Sunday on
        var now = local.InZoneLeniently(DateTimeZoneProviders.Tzdb[zone]).ToInstant();

        foreach (var (days, first, length) in rows)
        {
            var runs = QuartzConverting.LocalRuns(QuartzConverting.AcceptTrigger($"every {interval} weeks on {days} at 9am", zone, now), zone, 60);

            // Counted without weeks: the row that has the first run, and then the same days again and again
            var next = Enumerable.Range(0, 14).Select(local.Date.PlusDays)
                .First(date => (date + new LocalTime(9, 0)) > local && ((int)date.DayOfWeek % 7 - first + 7) % 7 < length);
            var rowStart = next.PlusDays(-(((int)next.DayOfWeek % 7 - first + 7) % 7));
            var expected = Enumerable.Range(0, 60)
                .SelectMany(count => Enumerable.Range(0, length).Select(index => rowStart.PlusDays(count * interval * 7 + index)))
                .Where(date => date >= next).Select(date => date + new LocalTime(9, 0)).Take(60);

            Assert.That(runs, Is.EqualTo(expected), $"{days} from {local}");
        }
    }

    /// <summary>
    /// Whatever the day of the trigger's creation is, the runs are those of calendar weeks from Monday, or from the first day of the row
    /// </summary>
    [TestCase("wednesday,saturday,sunday", 1)]
    [TestCase("tuesday,friday,saturday,sunday", 1)]
    [TestCase("weekends", 1)]
    [TestCase("thursday-sunday", 1)]
    [TestCase("friday-monday", 5)]
    [TestCase("saturday,sunday,monday", 6)]
    [TestCase("wednesday,saturday,sunday,monday", 6)]
    [TestCase("friday,sunday", 1)]
    [TestCase("tuesday,sunday", 1)]
    [TestCase("monday,thursday", 1)]
    [TestCase("sunday,monday", 0)]
    [TestCase("sunday,monday,thursday", 0)]
    public void CreatedOnAnyWeekday_CountsTheSameWeeks(string days, int weekStart)
    {
        var chosen = days switch
        {
            "weekends" => [6, 0],
            "thursday-sunday" => [4, 5, 6, 0],
            "friday-monday" => [5, 6, 0, 1],
            _ => days.Split(',').Select(day => (int)Enum.Parse<DayOfWeek>(day, ignoreCase: true)).ToArray()
        };
        foreach (var local in Enumerable.Range(0, 14).Select(day => new LocalDate(2027, 1, 3).PlusDays(day).At(new LocalTime(12, 0))))
        {
            var now = local.InZoneStrictly(DateTimeZoneProviders.Tzdb[NewYork]).ToInstant();
            var runs = QuartzConverting.LocalRuns(QuartzConverting.AcceptTrigger($"every 2 weeks on {days} at 9am", NewYork, now), NewYork, 40);

            var fitting = Enumerable.Range(1, 600).Select(local.Date.PlusDays).Where(date => chosen.Contains((int)date.DayOfWeek % 7)).ToList();
            var expected = fitting.Where(date => Period.DaysBetween(Week(fitting[0]), Week(date)) % 14 == 0).Select(date => date + new LocalTime(9, 0)).Take(40);
            Assert.That(runs, Is.EqualTo(expected), $"{days} from {local}");
        }

        LocalDate Week(LocalDate date) => date.PlusDays(-(((int)date.DayOfWeek - weekStart + 7) % 7));
    }

    [Test]
    public void MiddleOfTheWeekend_StartsWithSunday()
    {
        var now = new LocalDateTime(2027, 1, 9, 12, 0).InZoneStrictly(DateTimeZoneProviders.Tzdb[NewYork]).ToInstant(); // Saturday

        Assert.That(
            QuartzConverting.LocalRuns(QuartzConverting.AcceptTrigger("every 2 weeks on weekends at 9am", NewYork, now), NewYork, 3).Select(run => run.Date),
            Is.EqualTo(new[] { new LocalDate(2027, 1, 10), new LocalDate(2027, 1, 23), new LocalDate(2027, 1, 24) }));
    }

    /// <summary>
    /// From Sunday to the next counted Saturday are 13 days, and from Saturday to Sunday one
    /// </summary>
    [TestCase("every 2 weeks on friday,sunday at 9am", 48, true)]
    [TestCase("every 2 weeks on friday,sunday at 9am", 49, false)]
    [TestCase("every 2 weeks on tuesday,sunday at 9am", 120, true)]
    [TestCase("every 2 weeks on tuesday,sunday at 9am", 121, false)]
    [TestCase("every 2 weeks on sunday,monday at 9am", 24, true)]
    [TestCase("every 2 weeks on sunday,monday at 9am", 25, false)]
    [TestCase("every 2 weeks on weekends at 9am", 24, true)]
    [TestCase("every 2 weeks on weekends at 9am", 25, false)]
    public void MinInterval_MeasuresTheRealGap(string phrase, int hours, bool accepted) => Assert.That(
        QuartzConverting.Convert(phrase, minInterval: TimeSpan.FromHours(hours)) is ParseResult<IScheduleBuilder>.Success, Is.EqualTo(accepted));

    /// <summary>
    /// When the clocks skip the first run, the trigger starts before the change, in the same counted week
    /// </summary>
    [Test]
    public void SkippedFirstRun_StaysInTheCountedWeek()
    {
        // Midnight on Sunday, March 28, 2027 does not exist in Beirut
        const string beirut = "Asia/Beirut";
        var now = new LocalDateTime(2027, 3, 27, 12, 0).InZoneStrictly(DateTimeZoneProviders.Tzdb[beirut]).ToInstant(); // Saturday noon
        var runs = QuartzConverting.LocalRuns(QuartzConverting.AcceptTrigger("every 2 weeks on weekends", beirut, now), beirut, 3);

        Assert.That(runs.Select(run => run.Date), Is.EqualTo(new[] { new LocalDate(2027, 3, 28), new LocalDate(2027, 4, 10), new LocalDate(2027, 4, 11) }));
    }

    [TestCase("every 2 weeks on weekends at 9am")]
    [TestCase("every 2 weeks on friday-monday at 9am")]
    [TestCase("every 3 weeks on thursday-sunday at 9am")]
    [TestCase("every 2 weeks on sunday,monday at 9am")]
    [TestCase("every 2 weeks on wednesday,saturday,sunday at 9am")]
    [TestCase("every 2 weeks on friday,sunday at 9am")]
    [TestCase("every 2 weeks on sunday,monday,friday at 9am")]
    [TestCase("every 2 weeks on sunday-tuesday at 9am")]
    [TestCase("every 2 weeks on saturday-monday at 9am")]
    public void Phrase_ComesBack(string phrase)
    {
        foreach (var start in Enumerable.Range(0, 7).Select(day => QuartzConverting.Now + NodaTime.Duration.FromDays(day)))
        {
            var trigger = QuartzConverting.AcceptTrigger(phrase, NewYork, start);
            var text = QuartzConverting.Converter(start).ToNaturalLanguage(trigger);

            Assert.That((text as ParseResult<string>.Success)?.Value, Is.EqualTo(phrase), $"{text}");
        }
    }

    private static ParseResult<string> Describe(string rule, string start) => QuartzConverting.Converter().ToNaturalLanguage(
        TriggerBuilder.Create().WithSchedule(RecurrenceScheduleBuilder.Create(rule).InTimeZone(TimeZoneInfo.Utc)).StartAt(DateTimeOffset.Parse(start)).Build());

    // The week start of a rule makes no difference for days that it does not split. Without one, weeks start on Monday.
    [TestCase("FREQ=WEEKLY;INTERVAL=2;BYDAY=SA,SU", "every 2 weeks on weekends at 9am")]
    [TestCase("FREQ=WEEKLY;INTERVAL=2;WKST=SA;BYDAY=SA,SU", "every 2 weeks on weekends at 9am")]
    [TestCase("FREQ=WEEKLY;INTERVAL=2;WKST=WE;BYDAY=FR,SA,SU,MO", "every 2 weeks on friday-monday at 9am")]
    [TestCase("FREQ=WEEKLY;INTERVAL=2;WKST=MO;BYDAY=FR", "every 2 weeks on friday at 9am")]
    [TestCase("FREQ=WEEKLY;INTERVAL=2;BYDAY=WE,SA,SU", "every 2 weeks on wednesday,saturday,sunday at 9am")]
    [TestCase("FREQ=WEEKLY;INTERVAL=2;BYDAY=SU,FR", "every 2 weeks on friday,sunday at 9am")]
    [TestCase("FREQ=WEEKLY;INTERVAL=2;WKST=SU;BYDAY=SU,MO", "every 2 weeks on sunday,monday at 9am")]
    public void RuleThatKeepsTheRow_HasAPhrase(string rule, string text) =>
        Assert.That((Describe(rule, "2027-01-08T09:00:00Z") as ParseResult<string>.Success)?.Value, Is.EqualTo(text));

    [TestCase("FREQ=WEEKLY;INTERVAL=2;WKST=SU;BYDAY=SA,SU",
        "No HumanCron phrase says exactly this schedule. It runs every 2 weeks on Sunday and Saturday at 9am, and its weeks start on Sunday. The next run is on January 9, 2027 at 9am (UTC).")]
    [TestCase("FREQ=WEEKLY;INTERVAL=2;BYDAY=FR,SA,SU,MO",
        "No HumanCron phrase says exactly this schedule. It runs every 2 weeks on Monday, Friday, Saturday and Sunday at 9am, and its weeks start on Monday. The next run is on January 8, 2027 at 9am (UTC).")]
    [TestCase("FREQ=WEEKLY;INTERVAL=2;WKST=SU;BYDAY=FR,SU",
        "No HumanCron phrase says exactly this schedule. It runs every 2 weeks on Sunday and Friday at 9am, and its weeks start on Sunday. The next run is on January 8, 2027 at 9am (UTC).")]
    [TestCase("FREQ=WEEKLY;INTERVAL=2;BYDAY=SU,MO",
        "No HumanCron phrase says exactly this schedule. It runs every 2 weeks on Monday and Sunday at 9am, and its weeks start on Monday. The next run is on January 10, 2027 at 9am (UTC).")]
    public void RuleThatSplitsTheRow_IsRefusedWithItsWeekStart(string rule, string message) =>
        Assert.That(Describe(rule, "2027-01-08T09:00:00Z"), Is.EqualTo(new ParseResult<string>.Error(message, ParseErrorReason.NotSupportedByTarget)));

    /// <summary>
    /// Every rule of weeks with every week start: the phrase has the runs of the rule, or no phrase with these days has them
    /// </summary>
    [Test]
    [ByHand]
    public void EveryRuleOfWeeks_ComesBackOrIsRefused()
    {
        string[] names = ["SU", "MO", "TU", "WE", "TH", "FR", "SA"];
        var rules = from days in Enumerable.Range(1, 127)
            from weekStart in names
            from start in new[] { 3, 6, 9 } // Sunday, Wednesday, Saturday
            select (Rule: $"FREQ=WEEKLY;INTERVAL=2;WKST={weekStart};BYDAY={string.Join(',', names.Where((_, index) => (days >> index & 1) == 1))}",
                Days: string.Join(',', Enum.GetValues<DayOfWeek>().Where(day => (days >> (int)day & 1) == 1)).ToLowerInvariant(), Start: $"2027-01-{start:00}T09:00:00Z");
        var accepted = 0;

        var faults = rules.AsParallel().Select(one =>
        {
            var trigger = TriggerBuilder.Create().WithSchedule(RecurrenceScheduleBuilder.Create(one.Rule).InTimeZone(TimeZoneInfo.Utc)).StartAt(DateTimeOffset.Parse(one.Start)).Build();
            var first = trigger.GetFireTimeAfter(trigger.StartTimeUtc.AddSeconds(-1))!.Value;
            var text = Describe(one.Rule, one.Start);
            var isAccepted = text is ParseResult<string>.Success;
            if (isAccepted)
            {
                Interlocked.Increment(ref accepted);
            }

            // A refusal is right only when the phrase with the same days runs at other times
            var phrase = text is ParseResult<string>.Success success ? success.Value : $"every 2 weeks on {one.Days} at 9am";
            var back = QuartzConverting.AcceptTrigger(phrase, now: Instant.FromDateTimeOffset(first.AddMinutes(-1)));
            var isSame = QuartzConverting.Runs((global::Quartz.Extensibility.IOperableTrigger)trigger).Take(40).SequenceEqual(QuartzConverting.Runs(back).Take(40));
            return isSame == isAccepted ? null : $"{one}: {text}";
        }).OfType<string>().ToList();

        Assert.That(faults, Is.Empty);
        Assert.That(accepted, Is.GreaterThan(1000));
    }

    [TestCase("every 2 weeks on friday,saturday at 10pm", "every 2 weeks on weekends at 3am")]
    [TestCase("every 2 weeks on weekends at 10pm", "every 2 weeks on sunday,monday at 3am")]
    [TestCase("every 2 weeks on monday,saturday at 10pm", "every 2 weeks on tuesday,sunday at 3am")]
    public void Reader_SeesTheRowOnTheirOwnDays(string phrase, string text)
    {
        var result = QuartzConverting.Converter().ToNaturalLanguage(QuartzConverting.AcceptTrigger(phrase, NewYork), DateTimeZone.Utc);

        Assert.That((result as ParseResult<string>.Success)?.Value, Is.EqualTo(text), $"{result}");
    }

    [TestCase("every 2 years between 10pm and 6am", "every 2 years on January 1.")]
    [TestCase("every 24 months between 10pm and 6am", "every 24 months on January 1.")]
    public void WindowInSomeYears_NamesTheDay(string phrase, string runs) =>
        Assert.That(QuartzConverting.Refuse(phrase), Does.Contain($"It would run every hour from 12am to 6am and from 10pm to 11pm, {runs}"));
}
