using HumanCron.Hangfire;
using HumanCron.Abstractions;
using HumanCron.Converters.Unix;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.NCrontab.Abstractions;
using HumanCron.NCrontab.Converters;
using HumanCron.Parsing;
using HumanCron.Quartz;
using HumanCron.Quartz.Abstractions;
using NodaTime;
using System.Reflection;

namespace HumanCron.Tests.Converters;

/// <summary>
/// Every converter checks MinInterval against the schedule that will run, in both modes. The parser does not check it.
/// </summary>
[TestFixture]
public class MinIntervalTests
{
    private static readonly string[] Targets = ["Unix", "NCrontab", "Hangfire", "Quartz"];

    private static readonly TranslationMode[] Modes = Enum.GetValues<TranslationMode>();

    /// <summary>Phrase, and the smallest gap between two runs</summary>
    private static readonly string[][] EveryTarget =
    [
        ["every 15 minutes", "00:15:00"],
        ["every 6 hours", "06:00:00"],
        ["every day", "1.00:00:00"],
        ["every week", "7.00:00:00"],
        ["every 3 months", "90.00:00:00"],
        ["every year", "365.00:00:00"],
        ["every year in april,may", "30.00:00:00"],
        ["every monday", "7.00:00:00"],
        ["every weekday at 9am", "1.00:00:00"],
        ["every month on the 15th", "28.00:00:00"],
        ["every hour at minutes 0,15,30,45", "00:15:00"],
        ["every hour at minutes 0,10,20,30,40,50", "00:10:00"],
        ["every hour at minutes 30", "01:00:00"],
        ["every hour at minutes 5,55", "00:10:00"],
        ["every day at hours 9,15 at minutes 0,59", "00:59:00"],
        ["every 5 minutes between 0 and 30 of each hour", "00:05:00"],
        ["every day between minutes 0 and 30", "00:01:00"],
        ["every day at hours 0,6,12,18", "06:00:00"],
        ["every day at hours 9", "1.00:00:00"],
        ["every day at hours 23,0", "01:00:00"],
        ["every 2 hours between 9am and 5pm of each day", "02:00:00"],
        ["every day between hours 9 and 17", "01:00:00"],
        ["every day at hours 9 at minutes 0,20,40", "00:20:00"],
        ["every 5 minutes on monday", "00:05:00"],
        ["every 5 minutes in january on weekdays", "00:05:00"],
        ["every 5 minutes at hours 9,12", "00:05:00"],
        ["every 5 minutes between hours 9 and 17", "00:05:00"],
        ["every 5 minutes on january 1st", "00:05:00"],
        ["every 40 minutes between minutes 0 and 50", "00:20:00"],
        ["every 40 minutes between 0 and 50 of each hour", "00:20:00"],
        ["every 31 minutes between minutes 0 and 59", "00:29:00"],
        ["every 31 minutes between 0 and 59 of each hour", "00:29:00"],
        ["every 59 minutes between minutes 0 and 59", "00:01:00"],
        ["every 59 minutes between 0 and 59 of each hour", "00:01:00"],
        ["every 40 minutes between minutes 0 and 30", "01:00:00"],
        ["every 20 minutes between minutes 50 and 35", "00:20:00"],
        ["every hour between minutes 30 and 30", "01:00:00"],
        ["every 20 hours between hours 0 and 23", "04:00:00"],
        ["every 20 hours between 0 and 23 of each day", "04:00:00"],
        ["every 23 hours between hours 0 and 23", "01:00:00"],
        ["every 3 hours between hours 22 and 6", "03:00:00"],
        ["every 20 hours between hours 0 and 12", "1.00:00:00"],
    ];

    private static readonly string[][] WithSeconds =
    [
        ["every 30 seconds", "00:00:30"],
        ["every 1 seconds", "00:00:01"],
        ["every 30 seconds on monday", "00:00:30"],
        ["every 30 seconds at minutes 0,30", "00:00:30"],
    ];

    private static readonly string[][] WithLastDays =
    [
        ["every month on last day", "28.00:00:00"],
        ["every month on 4th to last day", "28.00:00:00"],
        ["every month on last day at hours 9,10", "01:00:00"],
    ];

    private static readonly string[][] Uneven =
    [
        ["every 14 minutes", "00:14:00"],
        ["every 16 minutes", "00:16:00"],
        ["every 2 weeks", "14.00:00:00"],
        ["every 5 months", "150.00:00:00"],
        ["every 2 years", "730.00:00:00"],
        ["every 2 days in january,february", "2.00:00:00"],
    ];

    private static IEnumerable<TestCaseData> Gaps() =>
        from target in Targets
        from row in EveryTarget
            .Concat(target == "Unix" ? [] : WithSeconds)
            .Concat(target is "Hangfire" or "Quartz" ? WithLastDays : [])
            .Concat(target == "Quartz" ? Uneven : [])
        select new TestCaseData(target, row[0], TimeSpan.Parse(row[1]));

    [TestCaseSource(nameof(Gaps))]
    public void Floor_IsTheSmallestRealGapInBothModes(string target, string phrase, TimeSpan gap)
    {
        foreach (var mode in Modes)
        {
            Assert.That(Reason(target, phrase, gap, mode), Is.Null, $"{mode}, at the floor");
            Assert.That(Reason(target, phrase, gap + TimeSpan.FromSeconds(1), mode), Is.EqualTo(ParseErrorReason.BelowMinInterval), $"{mode}, above it");
        }
    }

    /// <summary>Cron would restart these in every hour, day or month and run more often, so they are refused or exact</summary>
    [Test]
    public void UnevenIntervalWithAnotherClause_NeverRunsBelowTheFloor(
        [ValueSource(nameof(Targets))] string target, [ValueSource(nameof(Modes))] TranslationMode mode,
        [Values(
            "every 45 minutes on monday", "every 45 minutes between 9am and 5pm", "every 90 minutes on monday", "every 5 hours in january",
            "every 45 seconds on monday", "every 5 minutes between 9am and 5pm")] string phrase) =>
        Assert.That(Reason(target, phrase, TimeSpan.FromHours(4) + TimeSpan.FromSeconds(1), mode), Is.Not.Null);

    [Test]
    public void FloorThatForbidsNothing_AcceptsEverySchedule(
        [ValueSource(nameof(Targets))] string target, [ValueSource(nameof(Modes))] TranslationMode mode, [Values(null, 0, -5)] int? minutes) =>
        Assert.That(Reason(target, "every minute", minutes is { } value ? TimeSpan.FromMinutes(value) : null, mode), Is.Null);

    [Test]
    public void Message_HasTheFloorInItsLargestWholeUnit(
        [ValueSource(nameof(Targets))] string target, [ValueSource(nameof(Modes))] TranslationMode mode)
    {
        foreach (var (floor, text) in new Dictionary<string, string>
                 {
                     ["00:01:30"] = "90 seconds", ["00:15:00"] = "15 minutes", ["06:00:00"] = "6 hours", ["1.00:00:00"] = "1 day", ["2.00:00:00"] = "2 days"
                 })
        {
            Assert.That(
                Message(target, "every minute", TimeSpan.Parse(floor), mode),
                Is.EqualTo($"'every minute' runs more often than the minimum allowed interval of {text}"));
        }
    }

    [Test]
    public void Parser_LeavesTheFloorToTheConverters([ValueSource(nameof(Modes))] TranslationMode mode) => Assert.That(
        new NaturalLanguageParser().Parse("every minute", new ScheduleParserOptions { MinInterval = TimeSpan.FromDays(1), Mode = mode }),
        Is.TypeOf<ParseResult<ScheduleSpec>.Success>());

    /// <summary>
    /// Nothing checks the floor for a converter that forgets it. So every public method that takes options and text is
    /// called here, also those that do not exist yet.
    /// </summary>
    [Test]
    public void EveryConverterMethodThatTakesOptions_ChecksTheFloor([ValueSource(nameof(Modes))] TranslationMode mode)
    {
        object[] converters =
        [
            UnixCronConverter.Create(), NCrontabConverter.Create(), HangfireCronConverter.Create(), QuartzScheduleConverterFactory.Create()
        ];
        Type[] packages = [typeof(IHumanCronConverter), typeof(INCrontabConverter), typeof(IHangfireCronConverter), typeof(IQuartzScheduleConverter)];
        var methods = packages.SelectMany(type => type.Assembly.GetExportedTypes()).Where(type => type.IsInterface).SelectMany(type => type.GetMethods())
            .Where(method => method.GetParameters().Any(parameter => parameter.ParameterType == typeof(ScheduleParserOptions))).ToList();
        var options = new ScheduleParserOptions { TimeZone = DateTimeZone.Utc, MinInterval = TimeSpan.FromMinutes(15), Mode = mode };

        foreach (var method in methods)
        {
            var converter = converters.SingleOrDefault(method.DeclaringType!.IsInstanceOfType);
            Assert.That(converter, Is.Not.Null, $"{method.DeclaringType} has no converter in this test");

            var result = method.Invoke(converter, method.GetParameters().Select(Argument).ToArray())!;
            Assert.That(
                result.GetType().GetProperty("Reason")?.GetValue(result), Is.EqualTo(ParseErrorReason.BelowMinInterval),
                $"{method.DeclaringType!.Name}.{method.Name}: {result}");
        }

        Assert.That(methods.Select(method => method.DeclaringType!.Assembly).Distinct().Count(), Is.EqualTo(packages.Length));

        object? Argument(ParameterInfo parameter) =>
            parameter.ParameterType == typeof(string) ? "every 5 minutes"
            : parameter.ParameterType == typeof(ScheduleParserOptions) ? options
            : parameter.DefaultValue;
    }

    private static ParseErrorReason? Reason(string target, string phrase, TimeSpan? floor, TranslationMode mode) =>
        (Convert(target, phrase, floor, mode) as ParseResult<string>.Error)?.Reason;

    private static string? Message(string target, string phrase, TimeSpan? floor, TranslationMode mode) =>
        (Convert(target, phrase, floor, mode) as ParseResult<string>.Error)?.Message;

    private static ParseResult<string> Convert(string target, string phrase, TimeSpan? floor, TranslationMode mode) => target switch
    {
        "Unix" => UnixConverting.Convert(phrase, mode: mode, minInterval: floor),
        "NCrontab" => NCrontabConverting.Convert(phrase, mode: mode, minInterval: floor),
        "Hangfire" => HangfireConverting.Convert(phrase, mode: mode, minInterval: floor),
        _ => QuartzConverting.Convert(phrase, mode: mode, minInterval: floor) is ParseResult<global::Quartz.IScheduleBuilder>.Error error
            ? new ParseResult<string>.Error(error.Message, error.Reason)
            : new ParseResult<string>.Success("")
    };
}
