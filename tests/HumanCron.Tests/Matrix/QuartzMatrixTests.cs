using HumanCron.Cron;
using HumanCron.Models;
using HumanCron.Parsing;
using HumanCron.Tests.Converters;
using HumanCron.Tests.Cron;
using HumanCron.Tests.Engines;
using NodaTime;
using Quartz;
using Quartz.Extensibility;

namespace HumanCron.Tests.Matrix;

/// <summary>
/// Every phrase that Quartz runs with a cron trigger: the exact text, or a refusal. Accepted text runs through Quartz
/// and must run exactly when the compiled model says.
/// </summary>
[TestFixture]
public class QuartzMatrixTests
{
    private static readonly string[][] SpecialDays =
    [
        ["every month on 5th monday at 9am", "0 0 9 ? * MON#5"],
        ["every month on 2nd sunday at 9am", "0 0 9 ? * SUN#2"],
        ["every month on last sunday at 9am", "0 0 9 ? * SUNL"],
        ["every month on last saturday at 9am", "0 0 9 ? * SATL"],
        ["every month on weekday nearest the 1st at 9am", "0 0 9 1W * ?"],
        ["every month on weekday nearest the 29th at 9am", "0 0 9 29W * ?"],
        ["every month on weekday nearest the 30th at 9am", "0 0 9 30W * ?"],
        ["every month on weekday nearest the 31st at 9am", "0 0 9 31W * ?"],
        ["on last friday in january at 9am", "0 0 9 ? 1 FRIL"],
        ["every month on last day in year 2027", "0 0 0 L * ? 2027"],
        ["every 7 days on monday at 9am", "0 0 9 ? * MON"],
        ["every 120 minutes", "0 0 */2 * * ?"],
    ];

    private static IEnumerable<string[]> AcceptedRows() =>
        PhraseRows.Documented.Concat(PhraseRows.Seconds).Select(row => new[] { row[0], row[2] })
            .Concat(PhraseRows.QuartzAndHangfireOnly.Concat(PhraseRows.QuartzOnly).Concat(SpecialDays).Select(row => new[] { row[0], row[1] }));

    private static IEnumerable<TestCaseData> ExactRows() => AcceptedRows().Select(row => new TestCaseData(row[0], row[1]));

    private static IEnumerable<string> NotUnderstoodPhrases() => PhraseRows.NotUnderstood.Select(row => row[0]);

    private static IEnumerable<TestCaseData> EngineRows() =>
        from row in AcceptedRows()
        from zone in new[] { "America/New_York", "America/Phoenix" }
        select new TestCaseData(row[0], zone);

    [TestCaseSource(nameof(ExactRows))]
    public void Accepted_IsExact(string phrase, string cron)
    {
        var trigger = QuartzConverting.AcceptTrigger(phrase, "America/New_York");

        Assert.That(trigger, Is.InstanceOf<ICronTrigger>());
        Assert.That(((ICronTrigger)trigger).CronExpressionString, Is.EqualTo(cron));
        Assert.That(((ICronTrigger)trigger).TimeZone.Id, Is.EqualTo("America/New_York"));
        Assert.That(
            QuartzConverting.Accept(phrase, "America/New_York").Warnings.Select(warning => warning.Kind),
            Has.None.EqualTo(ParseWarningKind.StartTimeRequired).And.None.EqualTo(ParseWarningKind.ClockChange));
    }

    [TestCaseSource(typeof(PhraseRows), nameof(PhraseRows.ExactOrRefused))]
    public void Undocumented_IsExactOrRefused(string phrase, string _, string cron)
    {
        if (QuartzConverting.Convert(phrase) is ParseResult<IScheduleBuilder>.Success(var schedule))
        {
            Assert.That(((ICronTrigger)schedule.Build()).CronExpressionString, Is.EqualTo(cron));
        }
    }

    [Test]
    public void TextThatIsNotAPhrase_IsNotUnderstood(
        [ValueSource(nameof(NotUnderstoodPhrases))] string phrase) =>
        QuartzConverting.Refuse(phrase, ParseErrorReason.NotUnderstood);

    [Test]
    public void PhrasesNoTargetCanRun_AreRefused([Values] TranslationMode mode)
    {
        foreach (var row in PhraseRows.NotSupportedByTarget)
        {
            Assert.That(QuartzConverting.Refuse(row[0], mode: mode), Does.Contain(row[1]).And.Contain("Quartz"));
        }
    }

    [TestCaseSource(nameof(EngineRows))]
    public void Accepted_RunsWhenThePhraseSays(string phrase, string zoneId)
    {
        var start = QuartzConverting.Now.InZone(DateTimeZoneProviders.Tzdb[zoneId]).LocalDateTime;

        Assert.That(
            QuartzConverting.LocalRuns(QuartzConverting.AcceptTrigger(phrase, zoneId), zoneId, 7),
            Is.EqualTo(ModelFireTimes.Next(Model(phrase), start.PlusSeconds(-1), 7)));
    }

    [TestCaseSource(typeof(PhraseCombinations), nameof(PhraseCombinations.Intervals))]
    public void EveryCronCombination_RunsWhenThePhraseSays(string interval)
    {
        HashSet<string> seen = [];
        foreach (var phrase in PhraseCombinations.StartingWith(interval))
        {
            if (QuartzConverting.Convert(phrase) is not ParseResult<IScheduleBuilder>.Success(var schedule) ||
                schedule.Build() is not ICronTrigger { CronExpressionString: { } cron } || !seen.Add(cron))
            {
                continue;
            }

            // Weekly in days or hours is every week on that weekday, which only Quartz accepts
            var model = phrase.Replace("every 168 hours on ", "every ").Replace("every 7 days on ", "every ");
            Assert.That(
                new QuartzEngine().Next(cron, DateTimeZone.Utc, QuartzConverting.Now, 4),
                Is.EqualTo(ModelFireTimes.Next(Model(model), QuartzConverting.Now.InUtc().LocalDateTime, 4)),
                $"'{phrase}' became '{cron}'");
        }
    }

    /// <summary>
    /// The model has to agree with Quartz about months without that day, and Hangfire's model must stay as it is
    /// </summary>
    [Test]
    public void NearestWeekday_RunsOnTheLastWeekdayOfShorterMonths([Values(29, 30, 31)] int day)
    {
        var phrase = $"every month on weekday nearest the {day}{(day == 31 ? "st" : "th")}";
        var model = Model(phrase);
        var start = Instant.FromUtc(2026, 12, 31, 12, 0);

        Assert.That(
            new QuartzEngine().Next($"0 0 0 {day}W * ?", DateTimeZone.Utc, start, 12 * 28),
            Is.EqualTo(ModelFireTimes.Next(model, start.InUtc().LocalDateTime, 12 * 28)));
        Assert.That(model.SampleDates().Count(), Is.EqualTo(12 * 28));
        Assert.That(Compiling.Accept(phrase).SampleDates().Count(), Is.LessThan(12 * 28));
        Assert.That(
            QuartzConverting.Accept(phrase).Warnings.Single().Message, Does.EndWith("Those runs happen on the last weekday of the month instead."));
    }

    private static CronSchedule Model(string phrase) =>
        Compiling.Accept(phrase.Replace("every 7 days on ", "every ")).RunBy(CronDialect.Quartz);
}
