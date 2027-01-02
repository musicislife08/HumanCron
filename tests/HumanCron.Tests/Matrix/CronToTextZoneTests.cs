using HumanCron.Converters.Unix;
using HumanCron.Cron;
using HumanCron.Hangfire;
using HumanCron.Models;
using HumanCron.NCrontab.Converters;
using HumanCron.Parsing;
using HumanCron.Tests.Converters;
using HumanCron.Tests.Cron;
using HumanCron.Tests.Engines;
using NodaTime;
using NodaTime.Testing;

namespace HumanCron.Tests.Matrix;

/// <summary>
/// Cron text for a reader in another time zone. It is January 5, 2027, so New York is 5 hours behind UTC and Phoenix 7.
/// </summary>
[TestFixture]
public class CronToTextZoneTests
{
    private static DateTimeZone Zone(string id) => DateTimeZoneProviders.Tzdb[id];

    private static ParseResult<string> Unix(string cron, string server, string reader) =>
        new UnixCronConverter(new NaturalLanguageParser(), new FakeClock(UnixConverting.Now), Zone(server)).ToNaturalLanguage(cron, Zone(reader));

    private static ParseResult<string> NCrontab(string cron, string server, string reader) =>
        new NCrontabConverter(new NaturalLanguageParser(), new FakeClock(UnixConverting.Now), Zone(server)).ToNaturalLanguage(cron, Zone(reader));

    private static ParseResult<string> Hangfire(string cron, string job, string reader) =>
        new HangfireCronConverter(new NaturalLanguageParser(), new FakeClock(UnixConverting.Now)).ToNaturalLanguage(cron, Zone(job), Zone(reader));

    private static ParseResult<string>.Success Accept(ParseResult<string> result)
    {
        Assert.That(result, Is.TypeOf<ParseResult<string>.Success>(), $"{result}");
        return (ParseResult<string>.Success)result;
    }

    // Zones that always stay the same time apart give no warning
    [TestCase("0 6 * * 2", "UTC", "America/Phoenix", "every monday at 11pm")]
    [TestCase("0 6 * * 2-6", "UTC", "America/Phoenix", "every weekday at 11pm")]
    [TestCase("0 6 16 * *", "UTC", "America/Phoenix", "every month on the 15th at 11pm")]
    [TestCase("0 6 1 * *", "UTC", "America/Phoenix", "every month on the last day at 11pm")]
    [TestCase("0 15 31 12 *", "UTC", "Asia/Tokyo", "every year on january 1st at 12am")]
    [TestCase("0 16,19 * * *", "UTC", "America/Phoenix", "every day at hours 9,12")]
    [TestCase("0 9 * * *", "UTC", "Asia/Kolkata", "every day at 14:30")]
    [TestCase("0 * * * *", "UTC", "Asia/Kolkata", "every hour at minutes 30")]
    [TestCase("*/15 * * * *", "UTC", "Asia/Kolkata", "every 15 minutes")]
    [TestCase("0 9 * * 1-5", "America/Phoenix", "America/Phoenix", "every weekday at 9am")]
    public void Reader_SeesTheHourAndTheDayInTheirOwnTime(string cron, string server, string reader, string text)
    {
        var unix = Accept(Unix(cron, server, reader));

        Assert.Multiple(() =>
        {
            Assert.That(unix.Value, Is.EqualTo(text));
            Assert.That(unix.Warnings, Is.Empty);
            Assert.That(Accept(NCrontab($"0 {cron}", server, reader)).Value, Is.EqualTo(text));
            Assert.That(Accept(Hangfire(cron, server, reader)).Value, Is.EqualTo(text));
        });
    }

    [Test]
    public void DifferenceThatChanges_IsAWarning()
    {
        var unix = Accept(Unix("0 14 * * *", "UTC", "America/New_York"));
        var hangfire = Accept(Hangfire("0 14 * * *", "UTC", "America/New_York"));

        Assert.Multiple(() =>
        {
            Assert.That(unix.Value, Is.EqualTo("every day at 9am"));
            Assert.That(unix.Warnings, Is.EqualTo(new[]
            {
                new ParseWarning(
                    ParseWarningKind.ClockChange,
                    "The time difference between America/New_York and the server (UTC) changes. From March 14, 2027 to November 7, 2027 this will run at 10am instead of 9am.")
            }));
            Assert.That(hangfire.Warnings.Single().Message, Does.StartWith("The time difference between America/New_York and UTC changes."));
        });
    }

    [Test]
    public void WithoutAReader_TheTextHasTheTimesOfTheCron()
    {
        var converter = new UnixCronConverter(new NaturalLanguageParser(), new FakeClock(UnixConverting.Now), Zone("America/New_York"));

        Assert.That(Accept(converter.ToNaturalLanguage("0 14 * * *")), Is.EqualTo(new ParseResult<string>.Success("every day at 2pm")));
    }

    [TestCase("0 3 * * 5#3", "It is the day before the 3rd Friday, which is not always the 3rd Thursday")]
    [TestCase("0 3,12 * * 1", "One time is on Sunday and the other on Monday")]
    public void MoveThatNoPhraseSays_IsAnErrorThatSaysSo(string cron, string why)
    {
        var result = Hangfire(cron, "UTC", "America/New_York");

        Assert.That(result, Is.TypeOf<ParseResult<string>.Error>(), why);
        var error = (ParseResult<string>.Error)result;
        Assert.That(error.Reason, Is.EqualTo(ParseErrorReason.NotSupportedByTarget));
        Assert.That(error.Message, Does.StartWith("No HumanCron phrase says exactly when this runs in the time of America/New_York. In the time of UTC, it runs ").And.EndWith("."));
    }

    /// <summary>
    /// The phrase runs at the times of the engine, moved by the difference between the zones
    /// </summary>
    [Test]
    [ByHand]
    public void RandomText_MovesToTheReader([Values("America/New_York", "America/Phoenix", "Asia/Kolkata", "Pacific/Kiritimati", "Pacific/Niue")] string reader)
    {
        const int runs = 40;
        var random = new Random(reader.Length);
        var texts = Enumerable.Range(0, 1500).Select(_ => RandomCron.Create(random, CronDialect.Hangfire)).Distinct()
            .Where(cron => CronReader.Read(cron, CronDialect.Hangfire) is ParseResult<CronSchedule>.Success(var schedule) && schedule.SampleDates().Any()).ToList();
        var difference = NodaTime.Duration.FromSeconds(ZoneDifference.InSeconds(DateTimeZone.Utc, Zone(reader), UnixConverting.Now));
        var accepted = 0;

        var faults = texts.AsParallel().Select(cron =>
        {
            var text = Hangfire(cron, "UTC", reader);
            if (text is not ParseResult<string>.Success(var phrase))
            {
                // Without a phrase, the sentence is in the time of the job and says so
                var message = ((ParseResult<string>.Error)text).Message;
                var schedule = ((ParseResult<CronSchedule>.Success)CronReader.Read(cron, CronDialect.Hangfire)).Value;
                const string lead = "In the time of UTC, it runs ";
                var said = message.Contains(lead) ? SentenceRuns.Read(message[(message.IndexOf(lead, StringComparison.Ordinal) + lead.Length)..^1]) : null;
                return said is not null && said.Dates.SequenceEqual(schedule.SampleDates()) && said.Times.SequenceEqual(
                    from hour in schedule.Hours.Values(0, 23) from minute in schedule.Minutes.Values(0, 59) from second in schedule.Seconds.Values(0, 59) select new TimeOnly(hour, minute, second))
                    ? null
                    : $"{cron}: {message}";
            }

            Interlocked.Increment(ref accepted);
            var start = UnixConverting.Now.Plus(-NodaTime.Duration.FromSeconds(1));
            var expected = new HangfireEngine().Next(cron, DateTimeZone.Utc, start, runs).Select(run => (run.InUtc().ToInstant() + difference).InUtc().LocalDateTime);
            var actual = ModelFireTimes.Next(Compiling.Accept(phrase), (start + difference).InUtc().LocalDateTime, runs);
            return expected.Where(run => run.Year < 2080).SequenceEqual(actual.Where(run => run.Year < 2080)) ? null : $"{cron}: {phrase}";
        }).OfType<string>().ToList();

        TestContext.Out.WriteLine($"{reader}: {accepted} of {texts.Count} have a phrase");
        Assert.That(faults, Is.Empty);
        Assert.That(accepted, Is.GreaterThan(100));
    }
}
