using HumanCron.Converters.Unix;
using HumanCron.Cron;
using HumanCron.Cron.Days;
using HumanCron.Hangfire;
using HumanCron.Models;
using HumanCron.NCrontab.Converters;
using HumanCron.Parsing;
using HumanCron.Quartz.Converters;
using HumanCron.Tests.Converters;
using HumanCron.Tests.Cron;
using HumanCron.Tests.Engines;
using HumanCron.Tests.Matrix;
using NodaTime;
using NodaTime.Testing;
using Quartz;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using QuartzCronScheduleBuilder = Quartz.CronScheduleBuilder;

namespace HumanCron.Tests.RoundTrip;

/// <summary>
/// Cron to text to cron through the public converters, compared in the scheduler's own engine: the same runs, or a refusal. A refusal that says
/// when the cron runs must be true too.
/// </summary>
[TestFixture]
public partial class CronTextRoundTripTests
{
    private const int Runs = 20;

    private static readonly Instant Now = UnixConverting.Now;

    private static readonly CronDialect[] Dialects = [CronDialect.Unix, CronDialect.NCrontab, CronDialect.Hangfire, CronDialect.Quartz];

    // Values that appear in real cron texts. Every field is combined with the plain ones of the others.
    private static readonly string[] Minutes = ["0", "30", "5", "*", "*/5", "*/7", "*/15", "*/45", "0,30", "5,10,20", "0-30", "0-30/5", "0-59", "10-50/10"];
    private static readonly string[] Hours = ["9", "0", "23", "*", "*/2", "*/5", "*/6", "9,17", "9-17", "9-17/2", "0-23", "0-6,22,23"];
    private static readonly string[] Dates = ["*", "1", "15", "31", "1,15", "1,2,3", "1-15", "1-31", "*/2", "*/10", "1-15/3", "1-7,15-21", "1-5,25-31"];
    private static readonly string[] MonthsOfYear = ["*", "1", "12", "1-3", "1,4,7,10", "*/3", "*/2", "*/5", "jan", "JAN,APR", "oct-DEC"];
    private static readonly string[] DaysOfWeek = ["*", "1", "0", "1-5", "MON-FRI", "sun", "0,6", "1,3,5", "2-4", "*/2", "1-5/2", "tue,Thu"];

    private static IEnumerable<string> CommonCron()
    {
        string[][] fields = [Minutes, Hours, Dates, MonthsOfYear, DaysOfWeek];
        string[][] plain = [["0", "9", "*", "*", "*"], ["0", "0", "1", "*", "*"], ["*/15", "*", "*", "*", "1-5"], ["0", "9-17", "*", "1", "*"]];
        return from start in plain
            from first in Enumerable.Range(0, 5)
            from second in Enumerable.Range(first, 5 - first)
            from one in fields[first]
            from two in fields[second]
            let cron = start.Select((field, index) => index == second ? two : index == first ? one : field).ToArray()
            where cron[2] == "*" || cron[4] == "*" // both kinds of days are checked below
            select string.Join(' ', cron);
    }

    private static readonly string[] SpecialDays =
    [
        "L * *", "L-1 * *", "L-2 * *", "LW * *", "15W * *", "1W * *", "L 1 *", "L */3 *", "15W 1,7 *", "L-3 2 *", "* * 5#3", "* * 1#1", "* * 5L", "* */2 5#3", "* 1 0L", "* * 2#5"
    ];

    /// <summary>
    /// The texts in the form of a scheduler
    /// </summary>
    private static IEnumerable<string> Write(CronDialect dialect) => (
        dialect == CronDialect.Quartz ? CommonCron().Concat(from time in new[] { "0 9", "0 9,17", "*/15 *" } from days in SpecialDays select $"{time} {days}").Select(ToQuartz)
        : dialect == CronDialect.Hangfire ? CommonCron().Concat(from time in new[] { "0 9", "0 9,17", "*/15 *" } from days in SpecialDays select $"{time} {days}")
        : dialect == CronDialect.NCrontab ? CommonCron().Select(cron => $"0 {cron}")
        : CommonCron()).Distinct();

    private static string ToQuartz(string cron)
    {
        var fields = cron.Split(' ');
        var weekday = Regex.Replace(fields[4], "(?<![0-9#/])[0-6](?![0-9])", match => $"{int.Parse(match.Value) + 1}");
        return fields[4] == "*" ? $"0 {cron[..^1]}?" : $"0 {fields[0]} {fields[1]} ? {fields[3]} {weekday}";
    }

    private static ParseResult<string> ToText(string cron, CronDialect dialect, string zone = "UTC") =>
        dialect == CronDialect.Quartz ? QuartzConverting.Converter().ToNaturalLanguage(CronTrigger(cron, zone))
        : dialect == CronDialect.Hangfire ? new HangfireCronConverter(new NaturalLanguageParser(), new FakeClock(Now)).ToNaturalLanguage(cron)
        : dialect == CronDialect.NCrontab ? new NCrontabConverter(new NaturalLanguageParser(), new FakeClock(Now), DateTimeZoneProviders.Tzdb[zone]).ToNaturalLanguage(cron)
        : new UnixCronConverter(new NaturalLanguageParser(), new FakeClock(Now), DateTimeZoneProviders.Tzdb[zone]).ToNaturalLanguage(cron);

    private static ITrigger CronTrigger(string cron, string zone) => TriggerBuilder.Create()
        .WithSchedule(QuartzCronScheduleBuilder.Create(cron).InTimeZone(TimeZoneInfo.FindSystemTimeZoneById(zone))).StartAt(Now.ToDateTimeOffset()).Build();

    private static ParseResult<string> ToCron(string phrase, CronDialect dialect) =>
        dialect == CronDialect.Hangfire ? HangfireConverting.Convert(phrase)
        : dialect == CronDialect.NCrontab ? NCrontabConverting.Convert(phrase)
        : dialect == CronDialect.Unix ? UnixConverting.Convert(phrase)
        : QuartzConverting.ConvertToTrigger(phrase) switch
        {
            ParseResult<TriggerBuilder<IJob>>.Success(var builder) => new ParseResult<string>.Success(((ICronTrigger)builder.Build()).CronExpressionString!),
            var error => new ParseResult<string>.Error(((ParseResult<TriggerBuilder<IJob>>.Error)error).Message, ((ParseResult<TriggerBuilder<IJob>>.Error)error).Reason)
        };

    /// <summary>
    /// The runs of the engine. Unix has none. Where the two kinds of days do not meet, Hangfire reads it the same way.
    /// </summary>
    private static IReadOnlyList<LocalDateTime> RunsOf(string cron, CronDialect dialect)
    {
        ICronEngine engine = dialect == CronDialect.Quartz ? new QuartzEngine() : dialect == CronDialect.NCrontab ? new NCrontabEngine() : new HangfireEngine();

        // Hangfire refuses a step that is exactly as long as its field
        return engine.Next(dialect == CronDialect.Unix ? Regex.Replace(cron, @"^\*/60 |(?<=^\S+ )\*/24 ", "0 ") : cron, DateTimeZone.Utc, Now, Runs);
    }

    /// <summary>
    /// What is wrong with the text of a cron, or null when it is right or an honest refusal
    /// </summary>
    private static string? Check(string cron, CronDialect dialect, ConcurrentDictionary<string, string> refusals)
    {
        switch (ToText(cron, dialect))
        {
            case ParseResult<string>.Success(var phrase):
                if (ToCron(phrase, dialect) is not ParseResult<string>.Success(var back))
                {
                    // Quartz refuses a year that is over
                    return $"{cron}: the phrase is refused: {phrase}";
                }

                return RunsOf(cron, dialect).SequenceEqual(RunsOf(back, dialect)) ? null : $"{cron}: other runs: {phrase}: {back}";
            case ParseResult<string>.Error error:
                refusals[cron] = error.Message;
                if (MustHaveAPhrase(cron, dialect))
                {
                    return $"{cron}: has no phrase: {error.Message}";
                }

                if (Sentence().Match(error.Message) is not { Success: true } sentence)
                {
                    return null;
                }

                var schedule = ((ParseResult<CronSchedule>.Success)CronReader.Read(cron, dialect)).Value;
                var said = SentenceRuns.Read(sentence.Groups["sentence"].Value);
                return said.Dates.SequenceEqual(schedule.SampleDates()) &&
                       said.Times.SequenceEqual(from hour in schedule.Hours.Values(0, 23) from minute in schedule.Minutes.Values(0, 59) from second in schedule.Seconds.Values(0, 59) select new TimeOnly(hour, minute, second))
                    ? null
                    : $"{cron}: not true: {sentence.Value}";
            default:
                return $"{cron}: unknown result";
        }
    }

    /// <summary>
    /// Phrases have words for every minute and hour, every month, and every kind of day. What they lack are single seconds, and several kinds of
    /// days at the same time.
    /// </summary>
    private static bool MustHaveAPhrase(string cron, CronDialect dialect) =>
        CronReader.Read(cron, dialect) is ParseResult<CronSchedule>.Success(var schedule) && schedule.Seconds.Values(0, 59) is [0] &&
        schedule.Day is not (EitherDay or BothDays or WeekdaysOnDates or DaysAndLastDay) && schedule.SampleDates().Any();

    [GeneratedRegex(@"It runs (?<sentence>.+)\.$")]
    private static partial Regex Sentence();

    /// <summary>
    /// Ranges even come back in the same form. One that continues past midnight is written without that.
    /// </summary>
    [TestCase("0 9-17 * * *")]
    [TestCase("0 0-23 * * *")]
    [TestCase("0-30 * * * *")]
    [TestCase("30-59 * * * *")]
    [TestCase("15-45 * * * *")]
    [TestCase("0 0 1-15 * *")]
    [TestCase("0 0 16-31 * *")]
    [TestCase("0 0 1-7 * *")]
    [TestCase("15-45 9-17 * * *")]
    [TestCase("0-30 9-17 1-15 * *")]
    [TestCase("0 9-17/2 * * *")]
    [TestCase("0-30/5 * * * *")]
    [TestCase("0 0 1-15/3 * *")]
    public void Range_ComesBackInTheSameForm(string cron)
    {
        var quartz = ToQuartz(cron);

        Assert.Multiple(() =>
        {
            Assert.That(ComeBack(cron, CronDialect.Unix), Is.EqualTo(cron));
            Assert.That(ComeBack(cron, CronDialect.Hangfire), Is.EqualTo(cron));
            Assert.That(ComeBack($"0 {cron}", CronDialect.NCrontab), Is.EqualTo($"0 {cron}"));
            Assert.That(ComeBack(quartz, CronDialect.Quartz), Is.EqualTo(quartz));
        });
    }

    [TestCase("0 0 22-6 * * ?", "0 0 0-6,22,23 * * ?")]
    [TestCase("0 30 9 ? * MON-FRI", "0 30 9 ? * MON-FRI")]
    public void QuartzText_ComesBack(string cron, string expected) => Assert.That(ComeBack(cron, CronDialect.Quartz), Is.EqualTo(expected));

    private static string ComeBack(string cron, CronDialect dialect)
    {
        var text = ToText(cron, dialect);
        Assert.That(text, Is.TypeOf<ParseResult<string>.Success>(), $"{cron}: {text}");
        var back = ToCron(((ParseResult<string>.Success)text).Value, dialect);
        Assert.That(back, Is.TypeOf<ParseResult<string>.Success>(), $"{cron}: {text}: {back}");
        return ((ParseResult<string>.Success)back).Value;
    }

    [Test]
    public void CommonText_HasAPhraseThatRunsAtTheSameTimes([Values(0, 1, 2, 3)] int index)
    {
        ConcurrentDictionary<string, string> refusals = [];

        var texts = Write(Dialects[index]).ToList();
        TestContext.Out.WriteLine($"{Dialects[index].Name}: {texts.Count} common texts");

        var faults = texts.AsParallel().Select(cron => Check(cron, Dialects[index], refusals)).OfType<string>().ToList();

        Assert.Multiple(() =>
        {
            Assert.That(faults, Is.Empty);
            Assert.That(refusals, Is.Empty);
        });
    }

    [Test]
    [ByHand]
    public void RandomText_HasAPhraseThatRunsAtTheSameTimesOrAnHonestRefusal([Values(0, 1, 2, 3)] int index)
    {
        var dialect = Dialects[index];
        var random = new Random(11 + index);
        var texts = Enumerable.Range(0, 3000).Select(_ => RandomCron.Create(random, dialect)).Distinct()
            .Where(cron => CronReader.Read(cron, dialect) is ParseResult<CronSchedule>.Success).ToList();
        ConcurrentDictionary<string, string> refusals = [];

        var faults = texts.AsParallel().Select(cron => Check(cron, dialect, refusals)).OfType<string>().ToList();

        TestContext.Out.WriteLine($"{dialect.Name}: {texts.Count} texts, {refusals.Count} without a phrase");
        foreach (var kind in refusals.GroupBy(refusal => refusal.Value.Split('.')[0]).OrderByDescending(kind => kind.Count()))
        {
            TestContext.Out.WriteLine($"  {kind.Count()}: {kind.Key}, such as {string.Join(" | ", kind.Take(4).Select(refusal => refusal.Key))}");
        }

        Assert.That(faults, Is.Empty);
    }

    /// <summary>
    /// Everything a phrase can be turned into can be turned back, with no exception
    /// </summary>
    [Test]
    [ByHand]
    public void EveryPhrase_ComesBackWithTheSameRuns([Values(0, 1, 2, 3)] int index)
    {
        var dialect = Dialects[index];
        var phrases = PhraseCombinations.Intervals.SelectMany(PhraseCombinations.StartingWith)
            .Concat(new[] { PhraseRows.Documented, PhraseRows.QuartzAndHangfireOnly, PhraseRows.QuartzOnly, PhraseRows.Seconds, PhraseRows.ExactOrRefused, PhraseRows.CalendarIntervals }
                .SelectMany(rows => rows.Select(row => row[0]))).Distinct().ToList();
        ConcurrentDictionary<string, string> refusals = [];

        var results = phrases.AsParallel().Select(phrase => dialect == CronDialect.Quartz
            ? CheckTrigger(phrase)
            : ToCron(phrase, dialect) is ParseResult<string>.Success(var cron) ? Check(cron, dialect, refusals) ?? "" : null).OfType<string>().ToList();

        TestContext.Out.WriteLine($"{dialect.Name}: {results.Count} of {phrases.Count} phrases are accepted");
        Assert.Multiple(() =>
        {
            Assert.That(results, Has.Count.GreaterThan(300));
            Assert.That(results.Where(result => result != ""), Is.Empty);
            Assert.That(refusals, Is.Empty);
        });
    }

    private static string? CheckTrigger(string phrase)
    {
        if (QuartzConverting.ConvertToTrigger(phrase) is not ParseResult<TriggerBuilder<IJob>>.Success)
        {
            return null;
        }

        var trigger = QuartzConverting.AcceptTrigger(phrase);
        if (QuartzConverting.Converter().ToNaturalLanguage(trigger) is not ParseResult<string>.Success(var text))
        {
            return $"{phrase}: no text";
        }

        if (QuartzConverting.ConvertToTrigger(text) is not ParseResult<TriggerBuilder<IJob>>.Success)
        {
            return $"{phrase}: the text is refused: {text}";
        }

        var back = QuartzConverting.AcceptTrigger(text);
        return QuartzConverting.Runs(trigger).Take(Runs).SequenceEqual(QuartzConverting.Runs(back).Take(Runs)) ? "" : $"{phrase}: other runs: {text}";
    }
}
