using HumanCron.Models.Internal;
using HumanCron.Parsing;
using HumanCron.Tests.Matrix;

namespace HumanCron.Tests.Parsing;

/// <summary>
/// What the parser accepts and the parts it reads
/// </summary>
[TestFixture]
public class PhraseVocabularyTests
{
    private static IEnumerable<string> ValidPhrases() =>
        PhraseRows.Documented
            .Concat(PhraseRows.QuartzAndHangfireOnly)
            .Concat(PhraseRows.QuartzOnly)
            .Concat(PhraseRows.Seconds)
            .Concat(PhraseRows.PhoenixUserOnUtcServer)
            .Concat(PhraseRows.NotSupportedByTarget)
            .Concat(PhraseRows.MissingDetail)
            .Concat(PhraseRows.LastDayOfNamedMonths)
            .Concat(PhraseRows.CalendarIntervals)
            .Select(row => row[0])
            .Distinct();

    [TestCaseSource(nameof(ValidPhrases))]
    public void AcceptsEveryValidPhrase(string phrase)
    {
        var strict = PhraseParsing.Accept(phrase);
        var relaxed = PhraseParsing.Accept(phrase, TranslationMode.Relaxed);

        Assert.That(relaxed.ToString(), Is.EqualTo(strict.ToString()));
    }

    private static IEnumerable<TestCaseData> NotUnderstoodRows() =>
        PhraseRows.NotUnderstood.Select(row => new TestCaseData(row[0], row[1..]).SetArgDisplayNames(row[0]));

    [TestCaseSource(nameof(NotUnderstoodRows))]
    public void RefusesEveryInvalidPhrase(string phrase, string[] parts)
    {
        var message = PhraseParsing.Refuse(phrase);

        foreach (var part in parts)
        {
            Assert.That(message, Does.Contain(part));
        }
    }

    [TestCase("on 15 every month at 2pm", "every month on 15 at 2pm")]
    [TestCase("on 15 every 2 months at 9am", "every 2 months on 15 at 9am")]
    [TestCase("every monday at 9am in january", "every monday in january at 9am")]
    [TestCase("every 2 hours on monday", "every monday every 2 hours")]
    [TestCase("on monday every hour", "every hour on monday")]
    [TestCase("every monday, at 9am, in january", "every monday at 9am in january")]
    [TestCase("every day in year 2027 at 9am", "every day at 9am in year 2027")]
    [TestCase("every 5 minutes on monday between 0 and 30 of each hour", "every 5 minutes between 0 and 30 of each hour on monday")]
    public void ClausesMayComeInAnyOrder(string phrase, string sameAs) =>
        Assert.That(PhraseParsing.Accept(phrase).ToString(), Is.EqualTo(PhraseParsing.Accept(sameAs).ToString()));

    // Commas and spaces around a clause carry no meaning
    [TestCase("every day,at 9am", "every day at 9am")]
    [TestCase("every day , at 9am", "every day at 9am")]
    [TestCase("every day ,at 9am", "every day at 9am")]
    [TestCase("every day at 9am,on monday", "every day at 9am on monday")]
    [TestCase("every monday,wednesday,at 9am,in january", "every monday,wednesday at 9am in january")]
    [TestCase("every hour at minutes 0,30,on monday", "every hour at minutes 0,30 on monday")]
    [TestCase("every month,last friday", "every month on last friday")]
    [TestCase("every month,3rd friday", "every month on 3rd friday")]
    [TestCase("every day at 9am,", "every day at 9am")]
    [TestCase("every day,, at 9am", "every day at 9am")]
    // Plural weekdays
    [TestCase("every day on mondays at 9am", "every day on monday at 9am")]
    [TestCase("every mondays at 9am", "every monday at 9am")]
    [TestCase("every mondays,fridays", "every monday,friday")]
    [TestCase("every tuesdays-thursdays", "every tuesday-thursday")]
    [TestCase("every day between mondays and fridays", "every day between monday and friday")]
    [TestCase("every month on last fridays", "every month on last friday")]
    [TestCase("every month on 3rd fridays", "every month on 3rd friday")]
    [TestCase("every month on last weekdays", "every month on last weekday")]
    [TestCase("every tues", "every tuesday")]
    // Other small variations
    [TestCase("on january 1 st", "on january 1st")]
    [TestCase("every month on the 1 st , 15 th", "every month on the 1st, 15th")]
    [TestCase("every month on 3 rd friday", "every month on 3rd friday")]
    [TestCase("every month on last days", "every month on last day")]
    [TestCase("on the 15th of every months", "on the 15th")]
    [TestCase("every 2 hours between 9am and 5pm of each days", "every 2 hours between 9am and 5pm of each day")]
    [TestCase("every thurs at 9am", "every thursday at 9am")]
    [TestCase("every month last friday", "every month on last friday")]
    [TestCase("every month on the last friday of the month", "every month on last friday")]
    [TestCase("every month on last day of month", "every month on last day")]
    [TestCase("every month on day before last day", "every month on day before last")]
    [TestCase("on the 15th of every month at 9am", "on the 15th at 9am")]
    [TestCase("on the last day", "every month on last day")]
    public void WordsAroundADay_KeepTheirMeaning(string phrase, string sameAs) =>
        Assert.That(PhraseParsing.Accept(phrase).ToString(), Is.EqualTo(PhraseParsing.Accept(sameAs).ToString()));

    [TestCase("every 2 weeks on monday,thursday at 9am")]
    [TestCase("every day on monday, thursday")]
    public void WeekdayListAfterOn_KeepsEveryDay(string phrase) =>
        Assert.That(PhraseParsing.Accept(phrase).DayOfWeekList, Is.EqualTo(new[] { DayOfWeek.Monday, DayOfWeek.Thursday }));

    [Test]
    public void WeekdayRangeAfterOn_KeepsBothEnds()
    {
        var spec = PhraseParsing.Accept("every hour on monday-friday");

        Assert.That(spec.DayOfWeekStart, Is.EqualTo(DayOfWeek.Monday));
        Assert.That(spec.DayOfWeekEnd, Is.EqualTo(DayOfWeek.Friday));
    }

    [Test]
    public void DayOnlyPhrases_AreMonthly()
    {
        foreach (var phrase in new[] { "on 15", "on the 1st and 15th", "on january 15th", "on last day", "on 1st monday in march" })
        {
            var spec = PhraseParsing.Accept(phrase);

            Assert.That(spec.Unit, Is.EqualTo(IntervalUnit.Months), phrase);
            Assert.That(spec.Interval, Is.EqualTo(1), phrase);
        }
    }

    // LastDayOffset counts the days before the last day, like L-n.
    [TestCase("every month on 3rd to last day", 2)]
    [TestCase("every month on the 2nd to last day", 1)]
    [TestCase("every month on day before last", 1)]
    [TestCase("every month on 31st to last day", 30)]
    public void LastDayOffset_CountsDaysBeforeTheLastDay(string phrase, int offset)
    {
        var spec = PhraseParsing.Accept(phrase);

        Assert.That(spec.LastDayOffset, Is.EqualTo(offset));
        Assert.That(spec.IsLastDay, Is.False);
        Assert.That(spec.DayList, Is.Null);
    }

    [Test]
    public void FirstToLastDay_IsTheLastDay()
    {
        var spec = PhraseParsing.Accept("every month on 1st to last day");

        Assert.That(spec.IsLastDay, Is.True);
        Assert.That(spec.LastDayOffset, Is.Null);
    }

    [TestCase("every hour between 9am and 5pm", null)]
    [TestCase("every hour between 9am and 5pm of each day", null)]
    [TestCase("every 2 hours between 9am and 5pm", 2)]
    [TestCase("every 2 hours between hours 9 and 17", 2)]
    [TestCase("every 2 hours between 9 and 17 of each day", 2)]
    public void HourWindow_KeepsTheInterval(string phrase, int? step)
    {
        var spec = PhraseParsing.Accept(phrase);

        Assert.That(spec.HourStart, Is.EqualTo(9));
        Assert.That(spec.HourEnd, Is.EqualTo(17));
        Assert.That(spec.HourStep, Is.EqualTo(step));
    }

    // "between 9am and 5pm" ends at 5:00pm. "between hours 9 and 17" includes all of hour 17.
    [TestCase("every 30 minutes between 9am and 5pm", true)]
    [TestCase("every 30 minutes between 9 and 17 of each day", true)]
    [TestCase("every hour between 9am and 5pm at minutes 0,30", true)]
    [TestCase("every 30 minutes between hours 9 and 17", false)]
    [TestCase("every hour between 9am and 5pm at minutes 0", false)]
    [TestCase("every hour between 9am and 5pm at minutes 15", true)]
    [TestCase("every hour between 9am and 5pm between minutes 0 and 10", true)]
    [TestCase("every hour between 9am and 5pm between minutes 0 and 0", false)]
    [TestCase("every 40 minutes between 0 and 30 of each hour between 9am and 5pm", false)]
    [TestCase("every 60 minutes between 9am and 5pm", false)]
    [TestCase("every 30 seconds between 9am and 5pm", true)]
    [TestCase("every 30 seconds between 9am and 5pm at minutes 0", true)]
    [TestCase("every 2 hours between 9am and 5pm", false)]
    public void ClockWindow_EndsOnTheHour(string phrase, bool endsOnTheHour) =>
        Assert.That(PhraseParsing.Accept(phrase).EndsOnTheHour, Is.EqualTo(endsOnTheHour));

    [Test]
    public void RangeInTheSameUnit_KeepsTheInterval()
    {
        Assert.That(PhraseParsing.Accept("every 5 minutes between minutes 0 and 30").MinuteStep, Is.EqualTo(5));
        Assert.That(PhraseParsing.Accept("every 2 days between the 1st and 31st").DayStep, Is.EqualTo(2));
        Assert.That(PhraseParsing.Accept("every 3 months between the 1st and 15th").DayStep, Is.Null);
    }

    [Test]
    public void SteppedRange_KeepsTheOtherClauses()
    {
        var spec = PhraseParsing.Accept("every 2 hours between 9am and 5pm of each day on monday in jan-mar");

        Assert.That(spec.DayOfWeek, Is.EqualTo(DayOfWeek.Monday));
        Assert.That(((MonthSpecifier.List)spec.Month).Months, Is.EqualTo(new[] { 1, 2, 3 }));
    }
}
