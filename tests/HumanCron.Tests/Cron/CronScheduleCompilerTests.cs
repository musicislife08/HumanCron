using HumanCron.Cron;
using HumanCron.Cron.Days;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using HumanCron.Tests.Engines;
using HumanCron.Tests.Matrix;
using HumanCron.Tests.Parsing;
using NodaTime;

namespace HumanCron.Tests.Cron;

[TestFixture]
public class CronScheduleCompilerTests
{
    // The clock of PhraseRows: Tuesday, January 5, 2027, 12:00
    private static readonly LocalDateTime From = new(2027, 1, 5, 12, 0);

    [TestCase("every 6 hours at 2pm", new[] { 2, 8, 14, 20 })]
    [TestCase("every 6 hours", new[] { 0, 6, 12, 18 })]
    [TestCase("every 24 hours", new[] { 0 })]
    [TestCase("every 24 hours at 9am", new[] { 9 })]
    [TestCase("every hour between 9am and 5pm", new[] { 9, 10, 11, 12, 13, 14, 15, 16, 17 })]
    [TestCase("every 2 hours between hours 9 and 17", new[] { 9, 11, 13, 15, 17 })]
    [TestCase("every 5 hours between hours 0 and 23", new[] { 0, 5, 10, 15, 20 })]
    [TestCase("every day at hours 9,12,15,18", new[] { 9, 12, 15, 18 })]
    [TestCase("every 30 minutes between hours 22 and 6", new[] { 0, 1, 2, 3, 4, 5, 6, 22, 23 })]
    [TestCase("every 3 hours between 10pm and 6am", new[] { 1, 4, 22 })]
    [TestCase("every week", new[] { 0 })]
    public void Hours(string phrase, int[] expected) =>
        Assert.That(Compiling.Accept(phrase).Hours.Values(0, 23), Is.EqualTo(expected));

    [TestCase("every 30 minutes at 9:10am", new[] { 10, 40 })]
    [TestCase("every 30 minutes at 9am", new[] { 0, 30 })]
    [TestCase("every 60 minutes", new[] { 0 })]
    [TestCase("every 60 minutes at 9:10am", new[] { 10 })]
    [TestCase("every 6 hours at 2:20pm", new[] { 20 })]
    [TestCase("every 45 minutes between 0 and 59 of each hour", new[] { 0, 45 })]
    [TestCase("every 10 minutes between minutes 45 and 15", new[] { 5, 15, 45, 55 })]
    [TestCase("every day at 9am at minutes 0,30", new[] { 0, 30 })]
    public void Minutes(string phrase, int[] expected) =>
        Assert.That(Compiling.Accept(phrase).Minutes.Values(0, 59), Is.EqualTo(expected));

    [Test]
    public void SixtySeconds_IsEveryMinute()
    {
        var schedule = Compiling.Accept("every 60 seconds");
        Assert.That(schedule.HasSameFireTimes(Compiling.Accept("every minute")), Is.True);
        Assert.That(schedule.Seconds.Values(0, 59), Is.EqualTo(new[] { 0 }));
    }

    [TestCase("every month", new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 }, 1)]
    [TestCase("every month at 2pm", new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 }, 1)]
    [TestCase("every 3 months", new[] { 1, 4, 7, 10 }, 1)]
    [TestCase("every 12 months", new[] { 1 }, 1)]
    [TestCase("every 12 months on april 10", new[] { 4 }, 10)]
    [TestCase("every year", new[] { 1 }, 1)]
    [TestCase("every year on the 15th", new[] { 1 }, 15)]
    [TestCase("every year in april", new[] { 4 }, 1)]
    [TestCase("every year in april,may", new[] { 4, 5 }, 1)]
    public void MonthsAndDay(string phrase, int[] months, int day)
    {
        var schedule = Compiling.Accept(phrase);
        Assert.That(schedule.Months.Values(1, 12), Is.EqualTo(months));
        Assert.That(((DaysOfMonth)schedule.Day).Days.Values(1, 31), Is.EqualTo(new[] { day }));
    }

    [TestCase("every week", new[] { DayOfWeek.Sunday })]
    [TestCase("every friday-monday", new[] { DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Friday, DayOfWeek.Saturday })]
    [TestCase("every friday,monday", new[] { DayOfWeek.Monday, DayOfWeek.Friday })]
    [TestCase("every weekend", new[] { DayOfWeek.Sunday, DayOfWeek.Saturday })]
    public void Weekdays(string phrase, DayOfWeek[] expected) =>
        Assert.That(((DaysOfWeek)Compiling.Accept(phrase).Day).Days, Is.EqualTo(expected));

    [TestCase("every month between the 25th and 5th", new[] { 1, 2, 3, 4, 5, 25, 26, 27, 28, 29, 30, 31 })]
    [TestCase("every month between the 31st and 1st", new[] { 1, 31 })]
    [TestCase("every 2 days between the 1st and 9th of each month", new[] { 1, 3, 5, 7, 9 })]
    public void DaysOfMonthValues(string phrase, int[] expected) =>
        Assert.That(((DaysOfMonth)Compiling.Accept(phrase).Day).Days.Values(1, 31), Is.EqualTo(expected));

    private static IEnumerable<TestCaseData> WrittenForms()
    {
        yield return new TestCaseData("every 15 minutes", new Step(0, null, 15));
        yield return new TestCaseData("every 15 minutes at 9am", new Step(0, null, 15));
        yield return new TestCaseData("every 5 minutes between 0 and 30 of each hour", new Step(0, 30, 5));
        yield return new TestCaseData("every hour between minutes 0 and 30", new Step(0, 30, 1));
        yield return new TestCaseData("every 45 minutes between 0 and 59 of each hour", new Step(0, 59, 45));
        yield return new TestCaseData("every minute", new AnyValue());
    }

    [TestCaseSource(nameof(WrittenForms))]
    public void Minutes_KeepTheWrittenForm(string phrase, object expected) =>
        Assert.That(Compiling.Accept(phrase).Minutes, Is.EqualTo(expected));

    [Test]
    public void OtherFields_KeepTheWrittenForm()
    {
        Assert.That(Compiling.Accept("every 3 months").Months, Is.EqualTo(new Step(1, null, 3)));
        Assert.That(Compiling.Accept("every day between january and march").Months, Is.EqualTo(new Step(1, 3, 1)));
        Assert.That(Compiling.Accept("every 2 days between the 1st and 31st of each month").Day,
            Is.EqualTo(new DaysOfMonth(new Step(1, 31, 2))));
        Assert.That(Compiling.Accept("every day at hours 9,12").Hours, Is.TypeOf<ValueList>());
    }

    private static IEnumerable<TestCaseData> EngineRows() =>
        PhraseRows.Documented.Concat(PhraseRows.Seconds).Select(row => new TestCaseData(row[0], row[2]))
            .Concat(PhraseRows.QuartzAndHangfireOnly.Concat(PhraseRows.QuartzOnly).Select(row => new TestCaseData(row[0], row[1])));

    /// <summary>
    /// The compiled schedule runs exactly when Quartz runs the cron the phrase should become
    /// </summary>
    [TestCaseSource(nameof(EngineRows))]
    public void RunsWhenTheExpectedCronRuns(string phrase, string quartzCron) =>
        Assert.That(ModelFireTimes.Next(Compiling.Accept(phrase), From, 40),
            Is.EqualTo(new QuartzEngine().Next(quartzCron, DateTimeZone.Utc, From.InUtc().ToInstant(), 40)));

    [TestCaseSource(typeof(PhraseRows), nameof(PhraseRows.ExactOrRefused))]
    public void UndocumentedPhrase_IsExactOrRefused(string phrase, string unixCron, string quartzCron)
    {
        var parsed = new NaturalLanguageParser().Parse(phrase, new ScheduleParserOptions { TimeZone = DateTimeZone.Utc });
        if (parsed is ParseResult<ScheduleSpec>.Success(var spec))
        {
            Assert.That(ModelFireTimes.Next(Compiling.Accept(spec, phrase), From, 40),
                Is.EqualTo(new QuartzEngine().Next(quartzCron, DateTimeZone.Utc, From.InUtc().ToInstant(), 40)), unixCron);
        }
    }

    [TestCase("every 2 days",
        """This scheduler cannot run something every 2 days, because it starts counting again each month. If that is fine, use "every 2 days between the 1st and 31st of each month".""")]
    [TestCase("every 7 days",
        """This scheduler cannot run something every 7 days, because it starts counting again each month. Use "every week".""")]
    [TestCase("every 45 minutes",
        """This scheduler cannot run something every 45 minutes, because it starts counting again each hour. If that is fine, use "every 45 minutes between 0 and 59 of each hour".""")]
    [TestCase("every 45 seconds",
        """This scheduler cannot run something every 45 seconds, because it starts counting again each minute. The closest it can run is "every minute".""")]
    [TestCase("every 5 hours",
        """This scheduler cannot run something every 5 hours, because it starts counting again each day. If that is fine, use "every 5 hours between hours 0 and 23".""")]
    [TestCase("every 5 months",
        """This scheduler cannot run something every 5 months, because it starts counting again each year. If that is fine, use "every month on the 1st in january,june,november".""")]
    [TestCase("every 2 weeks",
        """This scheduler cannot run something every 2 weeks, because it cannot skip weeks. The closest it can run is "every month on the 1st and 15th".""")]
    [TestCase("every 2 years",
        """This scheduler cannot run something every 2 years, because it cannot skip years. The closest it can run is "every year".""")]
    [TestCase("every 90 minutes",
        """This scheduler cannot run something every 90 minutes, because it starts counting again each hour. The closest it can run is "every 2 hours".""")]
    [TestCase("every 30 minutes between 9am and 5pm",
        """This scheduler would also run at 5:30pm, because it can only stop at the end of an hour. To leave out the last hour, use "every 30 minutes between hours 9 and 16".""")]
    public void Refusal_SaysWhatFailedAndWhatWorks(string phrase, string message)
    {
        Assert.That(Compiling.Refuse(phrase), Is.EqualTo(message));
        Assert.That(Compiling.Suggestions(message), Is.Not.Empty);
    }

    [TestCase("every 59 minutes", "every hour")]
    [TestCase("every 168 hours", "every week")]
    [TestCase("every 16 hours at 3pm", "every day at 3pm")]
    [TestCase("every 45 minutes at 9:20am", "every hour at 9:20am")]
    [TestCase("every 40 minutes at 9:20am", "every hour at 9:20am")]
    [TestCase("every 48 hours", "every 2 days between the 1st and 31st of each month")]
    [TestCase("every 30 days", "every month")]
    [TestCase("every 45 days at 9am", "every 2 months at 9am")]
    [TestCase("every 4 weeks on friday at 9am", "every month on 1st friday at 9am")]
    [TestCase("every 45 minutes at 9:10am on monday", "every 45 minutes between 10 and 59 of each hour on monday")]
    [TestCase("every 5 hours at 2:30pm", "every 5 hours between hours 4 and 23 at minutes 30")]
    [TestCase("every 2 days at 9am in january", "every 2 days between the 1st and 31st in january at 9am")]
    [TestCase("every 5 months on the 15th at 9am", "every month on the 15th in january,june,november at 9am")]
    [TestCase("every 2 years on april 10 at 9am", "every year on april 10th at 9am")]
    [TestCase("every 45 minutes between 9am and 5pm", "every 45 minutes between 0 and 59 of each hour between hours 9 and 16")]
    [TestCase("every 3 months on april 10", "every month on the 10th in april")]
    public void Refusal_Suggests(string phrase, string suggestion) =>
        Assert.That(Compiling.Suggestions(Compiling.Refuse(phrase)), Does.Contain(suggestion));

    [TestCase("every 2 weeks on friday")]
    [TestCase("every 2 weeks on monday,thursday")]
    [TestCase("every 2 days on monday")]
    [TestCase("every 5 years")]
    [TestCase("every 1000 minutes between 9am and 5pm")]
    [TestCase("every 2 years on last friday")]
    [TestCase("every week between the 1st and 15th")]
    public void Refusal_WithoutAGoodAlternative_SuggestsNothing(string phrase) =>
        Assert.That(Compiling.Suggestions(Compiling.Refuse(phrase)), Is.Empty);

    [TestCase("every 3 hours between 9am and 5pm at minutes 15", new[] { 9, 12, 15 })]
    [TestCase("every 30 minutes between hours 9 and 17", new[] { 9, 10, 11, 12, 13, 14, 15, 16, 17 })]
    [TestCase("every hour between 9am and 5pm at minutes 0", new[] { 9, 10, 11, 12, 13, 14, 15, 16, 17 })]
    public void ClockWindow_IsValidWhenNothingRunsAfterIt(string phrase, int[] hours) =>
        Assert.That(Compiling.Accept(phrase).Hours.Values(0, 23), Is.EqualTo(hours));

    [Test]
    public void UnevenIntervalInAClockWindow_SaysThatTheLastHourIsLeftOut() =>
        Assert.That(Compiling.Refuse("every 45 minutes between 9am and 5pm"), Is.EqualTo(
            "This scheduler cannot run something every 45 minutes, because it starts counting again each hour. If that is fine, " +
            "use \"every 45 minutes between 0 and 59 of each hour between hours 9 and 16\". " +
            "This leaves out the last hour, because it would also run at 5:45pm."));

    [TestCase("every 15 minutes between 10pm and 6am", "6:15am", "every 15 minutes between hours 22 and 5")]
    [TestCase("every 15 minutes between 10pm and 12am", "12:15am", "every 15 minutes between hours 22 and 23")]
    [TestCase("every 30 seconds between 9am and 5pm", "5:00:30pm", "every 30 seconds between hours 9 and 16")]
    [TestCase("every 2 hours between 9am and 5pm at minutes 30", "5:30pm", "every 2 hours between hours 9 and 16 at minutes 30")]
    public void ClockWindow_IsRefusedWhenItRunsAfterTheClosingHour(string phrase, string run, string suggestion)
    {
        var message = Compiling.Refuse(phrase);
        Assert.That(message, Does.Contain($"also run at {run},"));
        Assert.That(Compiling.Suggestions(message), Is.EqualTo(new[] { suggestion }));
    }

    [TestCase("every monday between the 1st and 15th", "every day between the 1st and 15th", "every monday")]
    [TestCase("every monday between the 8th and 14th", "every month on 2nd monday")]
    [TestCase("every hour on january 1st on monday", "every hour on january 1st", "every hour on monday in january")]
    [TestCase("every day between the 1st and 15th on weekdays at 9am",
        "every day between the 1st and 15th at 9am", "every day on weekdays at 9am")]
    public void DayOfMonthWithWeekday_IsRefused(string phrase, params string[] suggestions)
    {
        var message = Compiling.Refuse(phrase);
        Assert.That(message, Does.Contain("both say which day"));
        Assert.That(Compiling.Suggestions(message), Is.EqualTo(suggestions));
    }

    /// <summary>
    /// The parser refuses these in strict mode and passes them on in relaxed mode
    /// </summary>
    [TestCase("every month on monday")]
    [TestCase("every month on weekdays")]
    [TestCase("every month on monday in january")]
    [TestCase("every month in january")]
    [TestCase("every 3 months in january")]
    [TestCase("every 12 months in january")]
    [TestCase("every year on monday")]
    [TestCase("every year on february 30")]
    [TestCase("every month on the 15th and 30th in february")]
    [TestCase("every month on weekday nearest the 31st in april")]
    [TestCase("every month on 30th to last day in february")]
    [TestCase("every month on 15 on monday")]
    public void PhraseOnlyRelaxedModeAccepts_IsRefused(string phrase) => Compiling.Refuse(phrase, TranslationMode.Relaxed);

    [TestCase("every year on february 29 in year 2027")]
    [TestCase("every month on 5th monday in february in year 2027")]
    [TestCase("every day in year 0000")]
    public void NeverRuns_IsRefused(string phrase) => Assert.That(Compiling.Refuse(phrase), Does.Contain("never"));

    [TestCase("every year on last day")]
    [TestCase("every year on last friday")]
    public void LastDayOfTheYear_NeedsAMonth(string phrase) =>
        Assert.That(Compiling.Suggestions(Compiling.Refuse(phrase)), Is.EqualTo(new[] { $"{phrase} in december", $"{phrase} in january" }));

    [TestCase("every 12 months on last day", "on last day")]
    [TestCase("every 12 months on last friday at 9am", "on last friday")]
    [TestCase("every 12 months on last weekday", "on last weekday")]
    [TestCase("every 12 months on 3rd to last day", "on 3rd to last day")]
    public void LastDayEveryTwelveMonths_NeedsAMonthLikeEveryYear(string phrase, string day)
    {
        var message = Compiling.Refuse(phrase);
        Assert.That(message, Does.StartWith($"\"every 12 months\" and \"{day}\" do not say which month to run in."));
        Assert.That(Compiling.Suggestions(message), Is.EqualTo(new[]
        {
            phrase.Replace(day, $"{day} in december"), phrase.Replace(day, $"{day} in january")
        }));
    }

    [TestCase("every 120 minutes", "every 2 hours")]
    [TestCase("every 180 seconds", "every 3 minutes")]
    [TestCase("every 720 minutes", "every 12 hours")]
    [TestCase("every 120 minutes at 2pm", "every 2 hours at 2pm")]
    [TestCase("every 360 minutes at 2:20pm on monday", "every 6 hours at 2:20pm on monday")]
    [TestCase("every 180 seconds at 9:05am", "every 3 minutes at 9:05am")]
    [TestCase("every 120 minutes between 9am and 5pm", "every 2 hours between 9am and 5pm")]
    [TestCase("every 180 minutes between hours 22 and 6", "every 3 hours between hours 22 and 6")]
    [TestCase("every 180 seconds between minutes 0 and 30", "every 3 minutes between minutes 0 and 30")]
    public void IntervalOfAWholeLargerUnit_IsThatUnit(string phrase, string same) =>
        Assert.That(Compiling.Accept(phrase), Is.EqualTo(Compiling.Accept(same)));

    /// <summary>
    /// The parser allows at most 1000, so these can only come from other code
    /// </summary>
    [TestCase(1440, IntervalUnit.Minutes, "every day")]
    [TestCase(7200, IntervalUnit.Seconds, "every 2 hours")]
    [TestCase(86400, IntervalUnit.Seconds, "every day")]
    public void LongIntervalOfAWholeLargerUnit_IsThatUnit(int interval, object unit, string same) =>
        Assert.That(Compiling.Accept(Spec(interval, (IntervalUnit)unit)), Is.EqualTo(Compiling.Accept(same)));

    private static IEnumerable<ScheduleSpec> IntervalsThatSkipAChosenField()
    {
        yield return Spec(1440, IntervalUnit.Minutes) with { HourStart = 9, HourEnd = 17 };
        yield return Spec(1440, IntervalUnit.Minutes) with { HourList = [9, 17] };
        yield return Spec(120, IntervalUnit.Minutes) with { MinuteList = [0, 30] };
        yield return Spec(7200, IntervalUnit.Seconds) with { MinuteStart = 0, MinuteEnd = 30 };
    }

    /// <summary>
    /// "every day between hours 9 and 17" runs every hour, so 1440 minutes must not become that
    /// </summary>
    [TestCaseSource(nameof(IntervalsThatSkipAChosenField))]
    public void IntervalLongerThanAChosenField_IsRefused(object spec) => Compiling.Refuse((ScheduleSpec)spec);

    [TestCase("every 48 hours", "every 2 days")]
    [TestCase("every 24 months", "every 2 years")]
    [TestCase("every 7 days", "every 7 days")]
    public void IntervalOfSeveralDaysOrYears_StaysRefused(string phrase, string same) =>
        Assert.That(Compiling.Suggestions(Compiling.Refuse(phrase)), Is.EqualTo(Compiling.Suggestions(Compiling.Refuse(same))));

    private static ScheduleSpec Spec(int interval, IntervalUnit unit) =>
        new() { Interval = interval, Unit = unit, TimeZone = DateTimeZone.Utc };

    [Test]
    public void Equality_ComparesTheWrittenForm()
    {
        var first = Compiling.Accept("every monday,friday at hours 9,12");
        var second = Compiling.Accept("every friday,monday at hours 9,12");
        Assert.That(first, Is.EqualTo(second));
        Assert.That(first.GetHashCode(), Is.EqualTo(second.GetHashCode()));
        Assert.That(Compiling.Accept("every hour at minutes 0,30"), Is.Not.EqualTo(Compiling.Accept("every 30 minutes")));
        Assert.That(Compiling.Accept("every monday,friday"), Is.Not.EqualTo(Compiling.Accept("every monday,thursday")));
    }

    [TestCase("every 5 minutes between minutes 0 and 30 at 2pm", "every 5 minutes between 0 and 30 of each hour at hours 14")]
    [TestCase("every hour at 2pm at minutes 15,45", "every hour at hours 14 at minutes 15,45")]
    public void PartWithoutAnyEffect_IsRefused(string phrase, string suggestion) =>
        Assert.That(Compiling.Suggestions(Compiling.Refuse(phrase)), Is.EqualTo(new[] { suggestion }));

    private static readonly string[] Intervals =
    [
        "every second", "every 45 seconds", "every 420 seconds", "every minute", "every 5 minutes", "every 45 minutes", "every 90 minutes",
        "every 120 minutes", "every 1000 minutes", "every hour", "every 6 hours", "every 5 hours", "every 16 hours", "every 19 hours", "every 36 hours", "every 168 hours",
        "every 1000 hours", "every day", "every 2 days", "every 14 days", "every 24 days", "every 100 days", "every 1000 days",
        "every week", "every 2 weeks", "every 4 weeks", "every 52 weeks", "every monday", "every month", "every 3 months", "every 5 months",
        "every 10 months", "every 12 months", "every 30 months", "every year", "every 2 years", "every 1000 years"
    ];

    private static readonly string[] Clauses =
    [
        "", "on monday", "on monday,friday", "on weekdays", "at 9am", "at 9:10am", "at 3:50pm", "at minutes 0,30", "between minutes 10 and 20",
        "between 45 and 15 of each hour", "at hours 9,17", "between hours 9 and 17", "between 9am and 5pm", "between 10pm and 6am",
        "between 9am and 9am", "on the 15th", "on the 1st and 31st", "between the 1st and 7th", "between the 25th and 5th", "on last day",
        "on day before last", "on 29th to last day", "on last weekday", "on last friday", "on 5th monday", "on weekday nearest the 31st",
        "on january 1st", "on february 30", "in january", "in january,april", "between june and august", "in year 2027"
    ];

    /// <summary>
    /// Messages that offer a choice, or keep only one part of the phrase, and say so. Their suggestions can run
    /// at another rate. Every other suggestion must run about as often as the phrase asks.
    /// </summary>
    private static readonly string[] ChoicesThatChangeTheRate =
    [
        "Use only one of them, for example", // a day of the month or a weekday
        "Use for example", // which weekday, day or month is meant
        "To run only then, use", // only in the hour of the time
        "To run in those months only, use" // the chosen months instead of the interval
    ];

    /// <summary>
    /// Nothing throws, everything a message suggests works, and it runs at most twice or half as often as asked
    /// </summary>
    [TestCaseSource(nameof(Intervals))]
    public void EveryCombination_CompilesOrSuggestsSomethingThatDoes(string interval)
    {
        foreach (var phrase in Clauses.SelectMany(first => Clauses.Select(second => $"{interval} {first} {second}")))
        {
            foreach (var mode in new[] { TranslationMode.Strict, TranslationMode.Relaxed })
            {
                var options = new ScheduleParserOptions { TimeZone = DateTimeZone.Utc, Mode = mode };
                if (new NaturalLanguageParser().Parse(phrase, options) is not ParseResult<ScheduleSpec>.Success(var spec) ||
                    CronScheduleCompiler.Compile(spec) is not ParseResult<CronSchedule>.Error error)
                {
                    continue;
                }

                var suggestions = Compiling.Suggestions(error.Message);
                foreach (var suggestion in suggestions)
                {
                    var schedule = Compiling.Accept(suggestion);
                    if (!ChoicesThatChangeTheRate.Any(error.Message.Contains))
                    {
                        Assert.That(RunRate.Of(schedule) / RunRate.Asked(spec), Is.InRange(0.5, 2), $"'{phrase}': {error.Message}");
                    }
                }

                // A quoted phrase at the end of a message is always a suggestion, so none was missed above
                if (error.Message.EndsWith("\".", StringComparison.Ordinal))
                {
                    Assert.That(suggestions, Is.Not.Empty, error.Message);
                }
            }
        }
    }

    [TestCase("every 30 minutes", "every hour at minutes 0,30", true)]
    [TestCase("every 30 minutes", "every hour at minutes 0,31", false)]
    [TestCase("every month on last day in january", "every month on the 31st in january", true)]
    [TestCase("every month on last day in february", "every month on the 28th in february", false)]
    [TestCase("every day", "every day on monday-sunday", true)]
    [TestCase("every day", "every month between the 1st and 31st", true)]
    [TestCase("every day", "every day in year 2027", false)]
    [TestCase("every weekday", "every monday-friday", true)]
    [TestCase("every month on weekday nearest the 31st", "every month on last weekday", false)]
    [TestCase("every month on weekday nearest the 31st", "every month on the weekday nearest the 31st", true)]
    [TestCase("every month on 5th friday", "every month on last friday", false)]
    public void HasSameFireTimes(string first, string second, bool expected)
    {
        Assert.That(Compiling.Accept(first).HasSameFireTimes(Compiling.Accept(second)), Is.EqualTo(expected));
        Assert.That(Compiling.Accept(second).HasSameFireTimes(Compiling.Accept(first)), Is.EqualTo(expected));
    }
}
