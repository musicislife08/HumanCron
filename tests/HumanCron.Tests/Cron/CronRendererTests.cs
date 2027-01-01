using HumanCron.Cron;
using HumanCron.Cron.Days;
using HumanCron.Models;
using HumanCron.Tests.Matrix;

namespace HumanCron.Tests.Cron;

[TestFixture]
public class CronRendererTests
{
    private static readonly CronSchedule Midnight =
        new(new ValueList([0]), new ValueList([0]), new ValueList([0]), new AnyValue(), new EveryDay(), null);

    private static IEnumerable<TestCaseData> QuartzRows() =>
        PhraseRows.Documented.Select(row => new TestCaseData(row[0], row[2]))
            .Concat(PhraseRows.QuartzAndHangfireOnly.Select(row => new TestCaseData(row[0], row[1])))
            .Concat(PhraseRows.QuartzOnly.Select(row => new TestCaseData(row[0], row[1])))
            .Concat(PhraseRows.Seconds.Select(row => new TestCaseData(row[0], row[2])));

    private static IEnumerable<TestCaseData> NCrontabRows() =>
        PhraseRows.Documented.Select(row => new TestCaseData(row[0], $"0 {row[1]}"))
            .Concat(PhraseRows.Seconds.Select(row => new TestCaseData(row[0], row[1])))
            .Append(new TestCaseData("every month on 1st monday", "0 0 0 1-7 * 1"))
            .Append(new TestCaseData("every month on 5th monday", "0 0 0 29-31 * 1"));

    private static IEnumerable<TestCaseData> HangfireRows() =>
        PhraseRows.QuartzAndHangfireOnly.Select(row => new TestCaseData(row[0], row[2]))
            .Concat(PhraseRows.Documented.Concat(PhraseRows.Seconds).Select(row => new TestCaseData(row[0], row[1])));

    [TestCaseSource(nameof(QuartzRows))]
    public void Quartz(string phrase, string cron) => Assert.That(Render(Compiling.Accept(phrase), CronDialect.Quartz), Is.EqualTo(cron));

    [TestCaseSource(nameof(NCrontabRows))]
    public void NCrontab(string phrase, string cron) => Assert.That(Render(Compiling.Accept(phrase), CronDialect.NCrontab), Is.EqualTo(cron));

    [TestCaseSource(nameof(HangfireRows))]
    public void Hangfire(string phrase, string cron) => Assert.That(Render(Compiling.Accept(phrase), CronDialect.Hangfire), Is.EqualTo(cron));

    private static IEnumerable<TestCaseData> MinuteForms()
    {
        yield return Form(new ValueList([1, 2]), "1,2");
        yield return Form(new ValueList([1, 2, 3]), "1-3");
        yield return Form(new ValueList([40, 5, 5]), "5,40");
        yield return Form(new Step(1, 2, 1), "1,2");
        yield return Form(new Step(1, 3, 1), "1-3");
        yield return Form(new Step(7, 7, 1), "7");
        yield return Form(new Step(0, 59, 1), "0-59");
        yield return Form(new Step(0, 30, 5), "0-30/5");
        yield return Form(new Step(0, 5, 23), "0");
        yield return Form(new Step(0, null, 45), "*/45");
        yield return Form(new Step(0, null, 90), "0");
        yield return Form(new Step(0, null, 1), "*");
        yield return Form(new Step(10, null, 20), "10,30,50");

        static TestCaseData Form(CronField field, string text) => new TestCaseData(field, text).SetArgDisplayNames(text);
    }

    [TestCaseSource(nameof(MinuteForms))]
    public void WritesThePlainestForm(object minutes, string text) =>
        Assert.That(Render(Midnight with { Minutes = (CronField)minutes }, CronDialect.Unix), Is.EqualTo($"{text} 0 * * *"));

    [Test]
    public void Hangfire_WritesSecondsOnlyWhenTheyAreNotZero()
    {
        Assert.That(Render(Midnight with { Seconds = new ValueList([30]) }, CronDialect.Hangfire), Is.EqualTo("30 0 0 * * *"));
        Assert.That(Render(Midnight with { Seconds = new ValueList([0, 30]) }, CronDialect.Hangfire), Is.EqualTo("0,30 0 0 * * *"));
        Assert.That(Render(Midnight, CronDialect.Hangfire), Is.EqualTo("0 0 * * *"));
        Assert.That(Render(Midnight with { Seconds = new Step(0, null, 60) }, CronDialect.Hangfire), Is.EqualTo("0 0 * * *"));
    }

    [TestCase("every 30 seconds", "Unix cron cannot use seconds. It can only start a job on the full minute.")]
    [TestCase("every day at 12pm in year 2027", "Unix cron cannot run only in the year 2027. It has no years, so every schedule repeats each year.")]
    [TestCase("every month on last day", "Unix cron cannot run on the last day of the month. It only knows dates, such as the 15th, and weekdays, such as every Friday.")]
    [TestCase("every month on 3rd to last day", "Unix cron cannot run on the 3rd to last day of the month. It only knows dates, such as the 15th, and weekdays, such as every Friday.")]
    [TestCase("every month on last weekday", "Unix cron cannot run on the last weekday of the month. It only knows dates, such as the 15th, and weekdays, such as every Friday.")]
    [TestCase("every month on last friday", "Unix cron cannot run on the last Friday of the month. It only knows dates, such as the 15th, and weekdays, such as every Friday.")]
    [TestCase("every month on 3rd friday", "Unix cron cannot run on the 3rd Friday of the month. It only knows dates, such as the 15th, and weekdays, such as every Friday.")]
    [TestCase("every month on weekday nearest the 15th", "Unix cron cannot run on the weekday nearest the 15th. It only knows dates, such as the 15th, and weekdays, such as every Friday.")]
    public void Unix_SaysWhichPartItLacks(string phrase, string message) => Assert.That(
        CronRenderer.Render(Compiling.Accept(phrase), CronDialect.Unix),
        Is.EqualTo(new ParseResult<string>.Error(message, ParseErrorReason.NotSupportedByTarget)));

    [Test]
    public void EveryDayRule_IsWrittenOrRefusedByEveryDialect()
    {
        DayRule[] rules =
        [
            new EveryDay(), new DaysOfMonth(new ValueList([1])), new DaysOfWeek([DayOfWeek.Monday]), new LastDay(0), new LastDayOfWeek(DayOfWeek.Monday),
            new LastWeekday(), new NearestWeekday(15), new NthWeekday(DayOfWeek.Monday, 2),
            new WeekdaysInWeeks([1, 3], [DayOfWeek.Monday]), new DaysAndLastDay([15]),
            new WeekdaysOnDates(new DaysOfMonth(new Step(1, 10, 1)), [DayOfWeek.Monday]),
            new EitherDay([new DaysOfWeek([DayOfWeek.Monday]), new LastDay(0)]), new BothDays(new LastDay(0), new DaysOfWeek([DayOfWeek.Monday]))
        ];
        var known = typeof(DayRule).Assembly.GetTypes().Where(type => type.IsSubclassOf(typeof(DayRule)));
        Assert.That(rules.Select(rule => rule.GetType()), Is.EquivalentTo(known), "a day rule without a test");

        CronDialect[] dialects = [CronDialect.Unix, CronDialect.NCrontab, CronDialect.Hangfire, CronDialect.Quartz];
        foreach (var dialect in dialects)
        {
            var texts = rules.Select(rule => CronRenderer.Render(Midnight with { Day = rule }, dialect))
                .OfType<ParseResult<string>.Success>().Select(success => success.Value).ToList();
            Assert.That(texts, Is.Unique.And.Not.Empty, dialect.Name);
        }
    }

    private static string Render(CronSchedule schedule, CronDialect dialect)
    {
        var result = CronRenderer.Render(schedule, dialect);

        Assert.That(result, Is.TypeOf<ParseResult<string>.Success>(), $"{result}");
        return ((ParseResult<string>.Success)result).Value;
    }
}
