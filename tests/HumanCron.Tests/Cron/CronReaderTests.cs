using HumanCron.Cron;
using HumanCron.Models;
using HumanCron.Tests.Engines;
using NodaTime;
using System.Text.RegularExpressions;

namespace HumanCron.Tests.Cron;

/// <summary>
/// The reader gives cron text the meaning that the scheduler's own engine gives it. Unix has no engine here, so text that Unix and
/// Hangfire read the same way runs in Hangfire's.
/// </summary>
[TestFixture]
public partial class CronReaderTests
{
    private const int Runs = 20;

    private static readonly Instant From = Instant.FromUtc(2027, 1, 5, 12, 0);

    private static readonly CronDialect[] Dialects = [CronDialect.Unix, CronDialect.NCrontab, CronDialect.Hangfire, CronDialect.Quartz];

    private static ICronEngine Engine(CronDialect dialect) =>
        dialect == CronDialect.Quartz ? new QuartzEngine() : dialect == CronDialect.NCrontab ? new NCrontabEngine() : new HangfireEngine();

    private static CronSchedule Accept(string cron, CronDialect dialect)
    {
        var result = CronReader.Read(cron, dialect);

        Assert.That(result, Is.TypeOf<ParseResult<CronSchedule>.Success>(), $"{dialect.Name} '{cron}': {result}");
        return ((ParseResult<CronSchedule>.Success)result).Value;
    }

    private static string Refuse(string cron, CronDialect dialect, ParseErrorReason reason)
    {
        var result = CronReader.Read(cron, dialect);

        Assert.That(result, Is.TypeOf<ParseResult<CronSchedule>.Error>(), $"{dialect.Name} '{cron}': {result}");
        var error = (ParseResult<CronSchedule>.Error)result;
        Assert.That(error.Reason, Is.EqualTo(reason), $"{dialect.Name} '{cron}': {error.Message}");
        return error.Message;
    }

    /// <summary>
    /// The next runs of the model, which looks 60 years ahead
    /// </summary>
    private static IReadOnlyList<LocalDateTime> RunsOf(CronSchedule schedule) => ModelFireTimes.Next(schedule, From.InUtc().LocalDateTime, Runs);

    private static IReadOnlyList<LocalDateTime> RunsOf(ICronEngine engine, string cron) =>
        engine.Next(cron, DateTimeZone.Utc, From, Runs).Where(run => run.Year <= From.InUtc().Year + 60).ToList();

    /// <summary>
    /// The forms that Unix, NCrontab and Hangfire read alike, in 5 fields
    /// </summary>
    private static readonly string[] Common =
    [
        "* * * * *", "*/15 * * * *", "*/45 * * * *", "*/59 * * * *", "0 * * * *", "0-30/5 * * * *", "0-30/40 * * * *", "0,15,30,45 * * * *", "5,1,3 * * * *",
        "0-0 * * * *", "0-59 0-23 1-31 * *", "0 */6 * * *", "0 */5 * * *", "0 */23 * * *", "0 9-17/2 * * *", "15-45 9-17 * * *", "0 23-23 * * *", "00 09 * * *",
        "0 9 1-15 * *", "0 9 1-15/3 * *", "0 0 */2 * *", "0 0 */10 * *", "0 0 */31 * *", "0 0 31 * *", "0 0 29 2 *", "0 9 1,15 * *", "0 9 1-3,5,7-20/4 * *",
        "30-59 * * * *", "15-45 * * * *", "0 6-18 * * *", "0 14-14 * * *", "0 0-23 * * *", "0-30 9-17 1-15 * *", "15-45 * 1-15 * *", "0 0 16-31 * *", "0 0 1-7 * *",
        "0 0 15-15 * *", "0 0 31-31 * *", "0 0 1-31 * *", "0 0 1 */3 *", "0 0 1 */12 *", "0 9 15 jan,APR *", "0 9 * Jan-mar *", "0 9 * 1-3/2 *", "0 9 1,15 1 *",
        "0 9 * * 0", "0 9 * * sun", "0 9 * * MON", "0 9 * * 1-5", "0 9 * * mon-FRI", "0 9 * * mon-5", "0 9 * * 6,0", "0 9 * * 0-6", "0 9 * * 1-5/2", "0 0 * * */2",
        "0 0 * * */3", "0 0 * * */7", "0  9  *  *  *", " 0 9 * * * ", "0 0 30 2 *"
    ];

    private static readonly string[] HangfireOnly =
    [
        "0 9 * * 7", "0 9 * * 5-7", "0 9 * * 0-7", "0 9 * * 7-1", "0 9 * * 7-0", "0 9 * * 7/2", "0 9 * * 1/2", "0 9 * * 2/5", "0 9 * * 4-7/3",
        "0 9 * * fri-mon", "0 9 * * 5-1/2", "0 9 * * 5-2/3", "0 22-6 * * *", "0 22-6/2 * * *", "45-15/10 * * * *", "0 0 25-5 * *", "0 0 28-3/2 * *", "0 0 1 11-2 *",
        "0 0 1 10-3/5 *", "5/15 * * * *", "50/20 * * * *", "0 9 ? * ?", "? 9 * * *", "0 0 ?/2 * *", "0\t9\t*\t*\t*", "0 9 13 * 5", "0 9 */2 * 1", "0 9 1-31 * 1",
        "0 9 13 * 0-6", "0 9 1-7,15-21 * 1", "0 9 L * *", "0 9 l * *", "0 9 L-2 * *", "0 9 L-0 * *", "0 9 L-30 * *", "0 9 LW * *", "0 9 lw * *", "0 9 15W * *",
        "0 9 15w * *", "0 9 31W * *", "0 9 * * 5#3", "0 9 * * fri#3", "0 9 * * 7#1", "0 9 * * 5L", "0 9 * * FRIL", "0 9 * * 7l", "0 9 L * 1", "0 9 15W * 1,2",
        "0 9 1-7 * 5L", "0 9 8-20 * 5#3", "0 9 L * 5L", "*/30 * * * * *", "30 0 9 * * *", "1,2,3 0 9 * * *"
    ];

    private static readonly string[] NCrontabOnly =
    [
        "0 9 * * Sunday", "0 9 * JANUARY *", "0 9 * * m", "0 9 * * monday-wed", "0 9 * * mon,w", "0 9 * ma *", "0 9 * * mon/2", "0 9 * jan/3 *", "0 9 * * 01", "000 9 * * *",
        "*/60 * * * *", "0 */24 * * *", "5/60 * * * *", "5/15 * * * *", "0 9 *,5 * *", "0 9 5,*/10 * *", "0 9 * * 1,*", "0 9 13 * 5", "0 9 */2 * 1", "0 9 1-7 * 1",
        "0 0 9 * * 1", "*/30 * * * * *", "30 0 9 * * *"
    ];

    private static readonly string[] QuartzOnly =
    [
        "0 0 9 ? * 1", "0 0 9 ? * 7", "0 0 9 ? * 1-7", "0 0 9 ? * fri-mon", "0 0 9 ? * 6-2", "0 0 9 ? * 6-2/2", "0 0 9 ? * 5-2/3", "0 0 9 ? * 1/2", "0 0 9 ? * 3/4",
        "0 0 9 ? * */3", "0 0 9 ? * 2-4/2,1", "0 0 9 ? * *", "0 0 9 ? * ?", "0 0 9 * * *", "0 0 9 * * MON-FRI", "0 0 9 13 * *", "0 0 9 13 * FRI", "0 0 9 */2 * MON",
        "0 0 9 1-31 * MON", "0 0 9 */1 * MON", "0 0 9 *,5 * MON", "0 0 9 13 * *,MON", "0 0 9 13 * 1-7", "0 0 9 L * MON", "0 0 9 13 * FRI#3", "0 0 9 L * FRIL",
        "0 0 9 L * ?", "0 0 9 L-2 * ?", "0 0 9 L-30 * ?", "0 0 9 LW * ?", "0 0 9 15W * ?", "0 0 9 31W * ?", "0 0 9 31W 2 ?", "0 0 9 1W,15W * ?", "0 0 9 20,15W * ?",
        "0 0 9 15,L * ?", "0 0 9 L,15 * ?", "0 0 9 1-5,L * ?", "0 0 9 31,L * ?", "0 0 9 */2,L * ?", "0 0 9 L-2,L * ?", "0 0 9 15,LW * ?", "0 0 9 L,L * ?", "0 0 9 */2,15W * ?",
        "0 0 9 ? * 6#3", "0 0 9 ? * fri#3", "0 0 9 ? * 6L", "0 0 9 ? * FRIL", "0 0 9 ? * L", "0 0 22-6 * * ?", "0 45-15/10 * * * ?", "0 0 0 25-5 * ?", "0 0 0 1 NOV-FEB ?",
        "0 5/15 * * * ?", "0 */5,7 * * * ?", "0 *,7 * * * ?", "0 000 9 * * ?", "0\t0\t9\t*\t*\t?", "0 0 9 * * ? *", "0 0 9 * * ? 2027", "0 0 9 1 1 ? 2029", "0 0 0 30 2 ?"
    ];

    /// <summary>
    /// Each form of each field, in both cases and with odd spaces
    /// </summary>
    private static readonly string[] QuartzBasics =
    [
        "0 */15 * * * ?", "0 */30 * * * ?", "0 */45 * * * ?", "*/30 * * * * ?", "*/45 * * * * ?", "*/15 * * * * ?", "* * * * * ?", "0 * * * * ?", "0 0 * * * ?",
        "0 0 */6 * * ?", "0 0 14 * * ?", "0 0 14 */2 * ?", "0 30 9 * * ?", "0 0 0 * * ?", "0 59 23 * * ?", "59 59 23 * * ?", "0 0 23 * * ?", "0 0 14 ? * MON",
        "0 0 14 ? * TUE", "0 0 14 ? * WED", "0 0 14 ? * THU", "0 0 14 ? * FRI", "0 0 14 ? * SAT", "0 0 14 ? * SUN", "0 0 14 ? * mon", "0 0 14 ? * tue",
        "0 0 14 ? * Wed", "0 0 14 ? * tHu", "0 0 14 ? * FrI", "0 0 14 ? * 2", "0 0 14 ? * 3", "0 0 14 ? * 4", "0 0 14 ? * 5", "0 0 14 ? * 6", "0 0 14 ? * 7",
        "0 0 14 ? * 1", "0 0 9 ? * MON-FRI", "0 30 9 ? * MON-FRI", "0 0 10 ? * SAT,SUN", "0 0 9 * 1 ?", "0 0 9 * 6 ?", "0 0 9 * 12 ?", "0 0 9 * 1-3 ?",
        "0 0 9 * 4-6 ?", "0 0 9 * 10-12 ?", "0 0 9 * 1,4,7,10 ?", "0 0 9 * * ?", "   0 */15 * * * ?", "0 */15 * * * ?   ", "0  */15  *  *  *  ?",
        "0\t*/15\t*\t*\t*\t?", "0 15 * * * ?", "0 0 9 * 1,2,3,4,5,6,7,8,9,10,11,12 ?", "0 0 0 L * ?", "0 0 12 L * ?", "0 30 14 L * ?", "0 0 0 L-2 * ?",
        "0 0 0 L-1 * ?", "0 0 0 LW * ?", "0 0 0 ? * 6L", "0 0 0 ? * 2L", "0 0 0 ? * FRIL", "0 0 0 L 1 ?", "0 0 0 L 12 ?", "0 0 0 L 1,4,7,10 ?", "0 0 17 ? * 6L",
        "0 0 9 ? * 2L", "0 0 0 ? 1 6L", "0 0 0 15W * ?", "0 0 0 1W * ?", "0 0 0 10W * ?", "0 0 0 20W * ?", "0 30 14 15W * ?", "0 0 9 1W 1,7 ?", "0 0 9 1W 1 ?",
        "0 0 0 ? * 6#3", "0 0 0 ? * 2#1", "0 0 0 ? * 5#2", "0 0 0 ? * 1#4", "0 0 0 ? * FRI#3", "0 0 0 ? * MON#1", "0 0 12 ? * 6#3", "0 0 9 ? 1 2#1",
        "0 0 0 ? 1,4,7,10 6#3", "0 0 17 ? * 6#5", "0 0 0 ? * 3#2", "0 0 0 ? * 4#3", "0 0 0 ? * 7#1", "0 0 0 31 2 ?", "0 0 0 31 4 ?", "0 0 0 31 6 ?", "0 0 0 31 9 ?",
        "0 0 0 31 11 ?", "0 0 0 29 2 ?", "0 0 9-17 * * ?", "0 0-30 * * * ?", "0 15-45 * * * ?", "0 0 9-17 * * MON-FRI", "0 0 0-6 * * SAT,SUN", "0-30 * * * * ?",
        "0 */15 9-17 * * ?", "0 0,30 9-17 * * ?", "0 0 0-23 * * ?", "0 0 14-14 * * ?", "0 0 6-18 * * ?", "0 30-59 * * * ?", "0 0-59 * * * ?", "0 0-0 * * * ?",
        "0 0 0 1-15 * ?", "0 0 0 16-31 * ?", "0 0 0 1-7 * ?", "0 0 0 15-15 * ?", "0 0 0 1-31 * ?", "0 15-45 9-17 * * ?", "0 0-30 9-17 1-15 * ?",
        "0 0-59 0-23 1-31 * ?", "0 0-30 22-6 * * ?", "0 15-45 * 1-15 * ?", "0 0 23-23 * * ?", "0 0 0 31-31 * ?"
    ];

    private static IEnumerable<TestCaseData> AcceptedText() =>
    [
        .. Common.SelectMany(cron => new[] { CronDialect.Unix, CronDialect.NCrontab, CronDialect.Hangfire }.Select(dialect => new TestCaseData(dialect.Name, cron))),
        new TestCaseData(CronDialect.Unix.Name, "0 9 * * 7"),
        new TestCaseData(CronDialect.Unix.Name, "0 9 * * 5-7"),
        new TestCaseData(CronDialect.Unix.Name, "0\t9\t*\t*\t*"),
        .. HangfireOnly.Select(cron => new TestCaseData(CronDialect.Hangfire.Name, cron)),
        .. NCrontabOnly.Select(cron => new TestCaseData(CronDialect.NCrontab.Name, cron)),
        .. QuartzOnly.Concat(QuartzBasics).Select(cron => new TestCaseData(CronDialect.Quartz.Name, cron))
    ];

    [TestCaseSource(nameof(AcceptedText))]
    public void Text_RunsLikeInTheEngine(string scheduler, string cron)
    {
        var dialect = Dialects.Single(known => known.Name == scheduler);

        Assert.That(RunsOf(Accept(cron, dialect)), Is.EqualTo(RunsOf(Engine(dialect), cron)));
    }

    /// <summary>
    /// The engines refuse all of these too, apart from the last group of Quartz, where the engine skips over what it does not understand
    /// </summary>
    private static readonly Dictionary<CronDialect, string[]> Invalid = new()
    {
        [CronDialect.Hangfire] =
        [
            "0 9 * * Sunday", "0 9 * JANUARY *", "0 9 L-31 * *", "0 9 1W,15W * *", "0 9 15,L * *", "0 9 32W * *", "0 9 * * 5#6", "0 9 * * 5#0", "0 9 * * 1#1,5#3",
            "0 9 * * L", "0 9 * * 1,5L", "*/90 * * * *", "*/60 * * * *", "0 */24 * * *", "0 0 */32 * *", "0 0 1 */13 *", "0 0 * * */8", "0-30/60 * * * *", "*/0 * * * *",
            "*/5/5 * * * *", "0,,5 * * * *", "0, * * * *", ",0 * * * *", "000 9 * * *", "60 * * * *", "+5 * * * *", "0 9 *,5 * *", "0 9 5,* * *", "0\n9 * * *",
            "0\u00a09 * * *", "0 0 9 * * * 2027", "0 9 *-5 * *", "0 9 5-* * *", "0 9 H * *", "0 0 ?,5 * *", "*/* * * * *", "0/0 * * * *", "99999999999 * * * *",
            "0 9 10-15W * *", "0 9 L/2 * *", "@reboot", "0 9 * * *l"
        ],
        [CronDialect.NCrontab] =
        [
            "0 9 * * 7", "0 9 ? * 1", "0 9 L * *", "0 9 15W * *", "0 9 * * 5#3", "0 9 * * 5L", "*/5/5 * * * *", "0,,5 * * * *", "0, * * * *", "60 * * * *", "+5 * * * *",
            "0\t9\t*\t*\t*", "0\n9 * * *", "@daily", "0 9 *-5 * *", "mon 9 * * *", "0 9 * * monx", "0 9 * * mondays", "0 9 * 0 *", "-5 * * * *", "5-10-15 * * * *",
            "0 0 14 * * ? 2025", "99999999999 * * * *"
        ],
        [CronDialect.Quartz] =
        [
            "0 0 9 ? * 0", "0 0 9 ? * 8", "0 0 9 ? * sunday", "0 0 9 ? * */8", "0 0 9 L-31 * ?", "0 0 9 L-5-L * ?", "0 0 9 32W * ?", "0 0 9 10-15W * ?",
            "0 0 9 ? * FRI#6", "0 0 9 ? * FRI#0", "0 0 9 ? * MON#1,FRI#3", "0 0 9 ? * MON,WED#1", "0 0 9 ? * L,MON", "0 0 9 ? * 2L,6L", "0 */90 * * * ?", "0 */60 * * * ?",
            "0 0 */24 * * ?", "0 0 0 */32 * ?", "0 */0 * * * ?", "0 5/0 * * * ?", "0 */5/5 * * * ?", "0 */ * * * ?", "0 / * * * ?", "0 60 * * * ?", "0 +5 * * * ?",
            "0\u00a00 9 * * ?", "0 0 9 1 1 ? 1969", "0 0 9 1 1 ? ?", "0 0 9 * *", "0 0 9 * * ? * 5", "@every_minute", "? 0 9 * * ?", "0 0 9 * ? ?", "0 0 9 *-5 * ?",
            "0 99999999999 * * * ?", "0 0 9 ?/2 * ?", "0 0 9 ? * MON#2L", "0 0 9 MON * ?", "0 0 9 5- * ?", "0 0 9 ? * L-2", "xyz */15 * * * ?", "0 */abc * * * ?", "0 0 9 * 13 ?", "0 0 9 * 0 ?",
            "0 0 9 * -1 ?", "0 0 9 * 1-2-3 ?", "0 0 9 * 3- ?", "0 0 9 * 1--3 ?", "0 0 9 * -3 ?", "0 0 9 * 1,abc,4 ?", "0 0 0 32 1 ?", "0 0 0 0 1 ?", "0 0 0 -1 1 ?",
            "0\u00a0*/15\u00a0*\u00a0*\u00a0*\u00a0?", "0 0 14 *", "0 0 14 * * ? * 2025", "* * * * * * * * * * * * * * * * * * * *", "0 0 9 ? * TUE-7", "0 0 9 * sep-10 ?"
        ]
    };

    /// <summary>
    /// Quartz runs these, but leaves something out without a word: an empty value, or a step or range behind a letter
    /// </summary>
    private static readonly string[] IgnoredByQuartz =
        ["0 0,,5 * * * ?", "0 0, * * * ?", "0 ,0 * * * ?", "0 /5 * * * ?", "0 0 9 15W/2 * ?", "0 0 9 ? * MONL-FRI", "0 0 9 * 1,,4 ?", "0 0 9 * ,1,4 ?", "0 0 9 * 1,4, ?"];

    /// <summary>
    /// A text can only be written the same way when a range stays a range
    /// </summary>
    [TestCase("Unix cron", "0-30 9-17 1-15 * *")]
    [TestCase("Unix cron", "30-59 0-23 16-31 * *")]
    [TestCase("Unix cron", "15-45 6-18 1-7 * *")]
    [TestCase("Unix cron", "0-59 0-23 1-31 * *")]
    [TestCase("Quartz", "0 0-30 9-17 1-15 * ?")]
    [TestCase("Quartz", "0 30-59 0-23 16-31 * ?")]
    [TestCase("Quartz", "0 15-45 6-18 1-7 * ?")]
    [TestCase("Quartz", "0 0-59 0-23 1-31 * ?")]
    public void Ranges_KeepTheirForm(string scheduler, string cron)
    {
        var schedule = Accept(cron, Dialects.Single(known => known.Name == scheduler));
        var fields = cron.Split(' ')[^5..];

        Assert.Multiple(() =>
        {
            Assert.That(schedule.Minutes, Is.EqualTo(Range(fields[0])));
            Assert.That(schedule.Hours, Is.EqualTo(Range(fields[1])));
            Assert.That(schedule.Day, Is.EqualTo(new HumanCron.Cron.Days.DaysOfMonth(Range(fields[2]))));
        });
    }

    private static Step Range(string text) => new(int.Parse(text.Split('-')[0]), int.Parse(text.Split('-')[1]), 1);

    [TestCase("Hangfire", "0 22-6 * * *")]
    [TestCase("Quartz", "0 0 22-6 * * ?")]
    public void WrappedRange_KeepsTheOrderInWhichItIsWritten(string scheduler, string cron) => Assert.That(
        Accept(cron, Dialects.Single(known => known.Name == scheduler)).Hours, Is.EqualTo(new ValueList([22, 23, 0, 1, 2, 3, 4, 5, 6])));

    /// <summary>
    /// Quartz 4.0.0 reads these in another way than 4.11.0, or only one of them accepts them. Found with 400,000 random texts. The reader gives the same
    /// answer whatever version is installed.
    /// </summary>
    [TestCase("0 0 9 ? * MON-FRI/2", "MON-FRI/2", "To run on every 2nd of them, write \"MON,WED,FRI\" instead.")]
    [TestCase("0 0 9 ? * mon-wed/2,SUN", "mon-wed/2", "To run on every 2nd of them, write \"MON,WED\" instead.")]
    [TestCase("0 0 9 ? * FRI-TUE/3", "FRI-TUE/3", "To run on every 3rd of them, write \"FRI,MON\" instead.")]
    [TestCase("0 0 9 ? * MON/2", "MON/2", "To run on every 2nd of them, write \"MON,WED,FRI\" instead.")]
    [TestCase("0 0 9 ? * TUE/1", "TUE/1", "Write \"TUE-SAT\" instead.")]
    [TestCase("0 0 9 1 JAN-MAR/2 ?", "JAN-MAR/2", "To run on every 2nd of them, write \"JAN,MAR\" instead.")]
    [TestCase("0 0 9 1 2,Aug/4 ?", "Aug/4", "To run on every 4th of them, write \"AUG,DEC\" instead.")]
    public void Quartz_RefusesAStepBehindAName(string cron, string item, string instead) => Assert.That(
        Refuse(cron, CronDialect.Quartz, ParseErrorReason.NotSupportedByTarget),
        Is.EqualTo($"Versions of Quartz run \"{item}\" differently, because some ignore or refuse a step behind a name. {instead}"));

    [TestCase("0 0 9 *,L * ?", "L")]
    [TestCase("0 0 9 15,l,* * ?", "15,l")]
    [TestCase("0 0 9 15W,*,LW * MON", "15W,LW")]
    public void Quartz_RefusesEveryDayTogetherWithALetter(string cron, string others) => Assert.That(
        Refuse(cron, CronDialect.Quartz, ParseErrorReason.NotSupportedByTarget),
        Does.StartWith("Versions of Quartz run \"").And.EndWith(
            $"\" differently. Some run every day, and others leave out the \"*\". Write \"*\" for every day, or \"{others}\" for only those days."));

    // What is written instead runs at the same times, and numbers never had this problem
    [TestCase("0 0 9 ? * MON,WED,FRI", "0 0 9 ? * 2-6/2")]
    [TestCase("0 0 9 ? * FRI,MON", "0 0 9 ? * 6-3/3")]
    [TestCase("0 0 9 ? * TUE-SAT", "0 0 9 ? * 3/1")]
    [TestCase("0 0 9 1 JAN,MAR ?", "0 0 9 1 1-3/2 ?")]
    [TestCase("0 0 9 ? * MON-FRI/1", "0 0 9 ? * 2-6")]
    public void Quartz_ReadsTheListAndTheNumbersAlike(string list, string numbers)
    {
        Assert.That(RunsOf(Accept(list, CronDialect.Quartz)), Is.EqualTo(RunsOf(Accept(numbers, CronDialect.Quartz))));
        Assert.That(RunsOf(new QuartzEngine(), list), Is.EqualTo(RunsOf(new QuartzEngine(), numbers)));
    }

    /// <summary>
    /// Only older versions accept these. One of them ignores the "#2".
    /// </summary>
    [TestCase("0 0 9 * JANUARY ?")]
    [TestCase("0 0 9 ? * MON-FRI#2")]
    public void TextThatOnlySomeVersionsOfQuartzAccept_IsNotUnderstood(string cron) => Refuse(cron, CronDialect.Quartz, ParseErrorReason.NotUnderstood);

    /// <summary>
    /// Text that no version accepts is not valid, whatever else is in it
    /// </summary>
    [TestCase("0 0 9 ? * MON-FRI/2,XYZ")]
    [TestCase("0 0 9 *,L * XYZ")]
    [TestCase("0 0 9 *,L,99 * ?")]
    [TestCase("0 99 9 ? * MON-FRI/2")]
    public void InvalidText_ComesBeforeTextThatVersionsReadDifferently(string cron) => Refuse(cron, CronDialect.Quartz, ParseErrorReason.NotUnderstood);

    private static IEnumerable<TestCaseData> InvalidText() =>
        Invalid.SelectMany(pair => pair.Value.Select(cron => new TestCaseData(pair.Key.Name, cron)));

    [TestCaseSource(nameof(InvalidText))]
    public void TextTheEngineRefuses_IsNotUnderstood(string scheduler, string cron)
    {
        var dialect = Dialects.Single(known => known.Name == scheduler);

        Refuse(cron, dialect, ParseErrorReason.NotUnderstood);
        Assert.That(() => Engine(dialect).Next(cron, DateTimeZone.Utc, From, 1), Throws.Exception, "the engine accepts it");
    }

    [TestCaseSource(nameof(IgnoredByQuartz))]
    public void TextThatQuartzReadsOnlyPartly_IsNotUnderstood(string cron)
    {
        Refuse(cron, CronDialect.Quartz, ParseErrorReason.NotUnderstood);
        Assert.That(new QuartzEngine().Next(cron, DateTimeZone.Utc, From, 1), Is.Not.Empty);
    }

    // The crontab manual has none of these
    [TestCase("5/15 * * * *", "only count through a range", false)]
    [TestCase("0 22-6 * * *", "22-23,0-6", true)]
    [TestCase("0-30 22-6 * * *", "22-23,0-6", true)]
    [TestCase("0 22-6/2 * * *", "22-23/2,0-6/2", true)]
    [TestCase("0 9 L * *", "Day of month", false)]
    [TestCase("0 9 15W * *", "Day of month", false)]
    [TestCase("0 9 * * 5#3", "Day-of-week", false)]
    [TestCase("0 9 ? * 1", "?", false)]
    [TestCase("0 9 *,5 * *", "Day of month", false)]
    [TestCase("0 9 * * Sunday", "Sunday", false)]
    [TestCase("*/0 * * * *", "Minute step", false)]
    [TestCase("*/5/5 * * * *", "Minute", false)]
    [TestCase("60 * * * *", "Minute must be 0-59, got: 60", false)]
    [TestCase("* * *", "must have 5 parts (got 3)", false)]
    [TestCase("* * * * * *", "must have 5 parts (got 6)", false)]
    [TestCase("@Daily", "@Daily", false)]
    [TestCase("banana", "got 1", false)]
    public void Unix_RefusesWhatTheManualDoesNotHave(string cron, string inMessage, bool suggests) =>
        Assert.That(Refuse(cron, CronDialect.Unix, ParseErrorReason.NotUnderstood), Does.Contain(inMessage).And.Contain(suggests ? "instead" : ""));

    /// <summary>
    /// NCrontab swaps the ends of a reversed range, and a step can be longer than its field
    /// </summary>
    [TestCase("0 22-6 * * *", "\"6-22\"")]
    [TestCase("0 9 * * fri-mon", "\"1-5\"")]
    [TestCase("0 0 25-5/2 * *", "\"5-25/2\"")]
    [TestCase("*/90 * * * *", "does not run every 90")]
    [TestCase("*/2000 * * * *", "does not run every 2000")]
    [TestCase("0 */25 * * *", "does not run every 25")]
    [TestCase("0 9 * * 1-5/10", "does not run every 10")]
    [TestCase("*/0 * * * *", "as if the step were 1")]
    public void NCrontab_RefusesWhatItRunsInASurprisingWay(string cron, string inMessage)
    {
        Assert.That(Refuse(cron, CronDialect.NCrontab, ParseErrorReason.NotSupportedByTarget), Does.Contain(inMessage));
        Assert.That(new NCrontabEngine().Next(cron, DateTimeZone.Utc, From, 1), Is.Not.Empty);
    }

    [Test]
    public void NCrontab_RunsAReversedRangeTheWayTheMessageSays() => Assert.That(
        new NCrontabEngine().Next("0 22-6 * * *", DateTimeZone.Utc, From, Runs), Is.EqualTo(new NCrontabEngine().Next("0 6-22 * * *", DateTimeZone.Utc, From, Runs)));

    [Test]
    public void Hangfire_LosesSundayInOneKindOfRange()
    {
        Assert.That(Refuse("0 9 * * 7-3/2", CronDialect.Hangfire, ParseErrorReason.NotSupportedByTarget), Does.Contain("leaves out Sunday"));
        Assert.That(new HangfireEngine().Next("0 9 * * 7-3/2", DateTimeZone.Utc, From, Runs).Select(run => run.DayOfWeek), Is.All.EqualTo(IsoDayOfWeek.Tuesday));
    }

    /// <summary>
    /// The manual says "either one", but cron itself looks at the first character and then wants both
    /// </summary>
    [TestCase("0 9 */2 * 1")]
    [TestCase("0 9 13 * */2")]
    [TestCase("0 9 */1 * 1")]
    public void Unix_RefusesDaysThatItsManualAndItsProgramReadDifferently(string cron) =>
        Assert.That(Refuse(cron, CronDialect.Unix, ParseErrorReason.NotSupportedByTarget), Does.Contain("crontab manual"));

    [Test]
    public void Unix_RunsWhenEitherDayMatches()
    {
        var either = RunsOf(Accept("0 9 13 * 5", CronDialect.Unix));

        Assert.That(either, Is.EqualTo(new QuartzEngine().Next("0 0 9 13 * FRI", DateTimeZone.Utc, From, Runs)));
        Assert.That(RunsOf(Accept("0 9 1-31 * 5", CronDialect.Unix)), Is.EqualTo(RunsOf(Accept("0 9 * * *", CronDialect.Unix))));
    }

    [TestCase("@yearly", "0 0 1 1 *")]
    [TestCase("@annually", "0 0 1 1 *")]
    [TestCase("@monthly", "0 0 1 * *")]
    [TestCase("@weekly", "0 0 * * 0")]
    [TestCase("@daily", "0 0 * * *")]
    [TestCase("@midnight", "0 0 * * *")]
    [TestCase("@hourly", "0 * * * *")]
    public void Nickname_MeansItsCron(string nickname, string cron)
    {
        var expected = new HangfireEngine().Next(cron, DateTimeZone.Utc, From, Runs);

        Assert.Multiple(() =>
        {
            Assert.That(RunsOf(Accept(nickname, CronDialect.Unix)), Is.EqualTo(expected));
            Assert.That(RunsOf(Accept(nickname, CronDialect.Hangfire)), Is.EqualTo(expected));
            Assert.That(RunsOf(Accept(nickname.ToUpperInvariant(), CronDialect.Quartz)), Is.EqualTo(expected));
            Assert.That(new QuartzEngine().Next(nickname, DateTimeZone.Utc, From, Runs), Is.EqualTo(expected));
        });
    }

    [Test]
    public void Nicknames_OfOneScheduler()
    {
        Assert.That(Accept("@every_minute", CronDialect.Hangfire).HasSameFireTimes(Accept("* * * * *", CronDialect.Hangfire)));
        Assert.That(Accept("@Every_Second", CronDialect.Hangfire).HasSameFireTimes(Accept("* * * * * *", CronDialect.Hangfire)));
        Assert.That(Refuse("@reboot", CronDialect.Unix, ParseErrorReason.NotSupportedByTarget), Does.Contain("when the computer starts"));
    }

    [Test]
    public void Hangfire_AcceptsNoSpacesAroundNicknames() =>
        Assert.That(Refuse(" @daily", CronDialect.Hangfire, ParseErrorReason.NotUnderstood), Does.Contain("does not know"));

    [TestCase("0 0 9 1 1 ? 2027-2029")]
    [TestCase("0 0 9 1 1 ? 2027,2029")]
    [TestCase("0 0 9 1 1 ? 2027/2")]
    [TestCase("0 0 9 1 1 ? */2")]
    public void Quartz_RefusesSeveralYears(string cron) =>
        Assert.That(Refuse(cron, CronDialect.Quartz, ParseErrorReason.NotSupportedByTarget), Does.Contain("only name one year"));

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("\t\t\t")]
    [TestCase("  \t  ")]
    [TestCase("\n\n")]
    [TestCase(null)]
    public void EmptyText_IsNotUnderstood(string? cron)
    {
        foreach (var dialect in Dialects)
        {
            Assert.That(Refuse(cron!, dialect, ParseErrorReason.NotUnderstood), Does.Contain("cannot be empty"));
        }
    }

    [Test]
    public void LongText_IsRefusedBeforeItIsRead()
    {
        foreach (var dialect in Dialects)
        {
            Assert.That(Refuse(string.Concat(Enumerable.Repeat("1,", 500)) + "1 * * * *", dialect, ParseErrorReason.NotUnderstood), Does.Contain("maximum length"));
        }
    }

    [TestCase("0 */15 * * *", 5)]
    [TestCase("*/15 * *", 3)]
    [TestCase("0 */15", 2)]
    [TestCase("*", 1)]
    [TestCase("0 0 */15 * * * ? 2025", 8)]
    public void Quartz_NamesTheNumberOfParts(string cron, int parts) => Assert.That(
        Refuse(cron, CronDialect.Quartz, ParseErrorReason.NotUnderstood),
        Is.EqualTo($"Quartz expressions must have 6 or 7 parts (got {parts}). Format: second minute hour day month dayOfWeek [year]"));

    /// <summary>
    /// Random text: whatever the engine refuses is refused, and whatever is read runs at the same times
    /// </summary>
    [Test]
    [ByHand]
    public void RandomText_RunsLikeInTheEngine([Values(0, 1, 2, 3)] int index)
    {
        var dialect = Dialects[index];
        var engine = Engine(dialect);
        var random = new Random(20270105 + index);
        var texts = Enumerable.Range(0, 4000).Select(_ => RandomCron.Create(random, dialect)).Distinct().ToList();

        var results = texts.AsParallel().AsOrdered().Select(cron =>
        {
            IReadOnlyList<LocalDateTime>? runs;
            try
            {
                runs = RunsOf(engine, cron);
            }
            catch (Exception)
            {
                runs = null;
            }

            var read = CronReader.Read(cron, dialect);
            if (dialect == CronDialect.Quartz && StepBehindAName().IsMatch(cron))
            {
                // The installed version cannot tell what others do
                return read is ParseResult<CronSchedule>.Error ? null : $"read, but versions differ: {cron}";
            }

            return read switch
            {
                // Hangfire refuses the step that is exactly as long as the field. The manual does not.
                ParseResult<CronSchedule>.Success when runs is null => dialect == CronDialect.Unix && (cron.Contains("/60 ") || cron.Contains("/24 "))
                    ? null
                    : $"read, but the engine refuses it: {cron}",
                // Unix needs only one of two kinds of days to match, which Hangfire does not
                ParseResult<CronSchedule>.Success { Value.Day: HumanCron.Cron.Days.EitherDay or HumanCron.Cron.Days.EveryDay } when dialect == CronDialect.Unix => null,
                ParseResult<CronSchedule>.Success(var schedule) when !RunsOf(schedule).SequenceEqual(runs) => $"runs at other times: {cron}",
                ParseResult<CronSchedule>.Error { Reason: ParseErrorReason.NotUnderstood } when runs is not null && dialect != CronDialect.Unix => $"refused, but the engine runs it: {cron}",
                ParseResult<CronSchedule>.Error { Reason: ParseErrorReason.NotSupportedByTarget } error when dialect == CronDialect.Quartz => $"{error.Message}: {cron}",
                _ => null
            };
        }).OfType<string>().ToList();

        Assert.That(results, Is.Empty);
    }

    [GeneratedRegex("[A-Za-z]{3}/(?!1(?![0-9]))|(?<!-)[A-Za-z]{3}/1(?![0-9])")]
    private static partial Regex StepBehindAName();

    [Test]
    [ByHand]
    public void RandomGarbage_NeverThrows()
    {
        const string characters = "0123456789 ,-*/?LWlw#@\t\n\u0663\u00a0\ud83cMONjan+.:;";
        var random = new Random(4711);
        var texts = Enumerable.Range(0, 20_000)
            .Select(_ => string.Concat(random.GetItems(characters.AsSpan(), random.Next(1, 30)))).ToList();

        Assert.DoesNotThrow(() =>
        {
            foreach (var text in texts)
            {
                foreach (var dialect in Dialects)
                {
                    CronReader.Read(text, dialect);
                }
            }
        });
    }
}
