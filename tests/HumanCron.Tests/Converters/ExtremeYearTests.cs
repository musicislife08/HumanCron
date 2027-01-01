using HumanCron.Models;
using HumanCron.Parsing;
using HumanCron.Tests.Matrix;

namespace HumanCron.Tests.Converters;

/// <summary>
/// Dates of the first and last year that .NET knows have no month before or after them. No input may throw, whatever is calculated with them.
/// </summary>
[TestFixture]
public class ExtremeYearTests
{
    private static readonly string[] Years = ["0001", "0002", "9999"];

    private static readonly string[] Schedules =
    [
        "every 5 days between the 16th and 3rd", "every 2 days between the 20th and 10th", "every 30 days between the 31st and 5th",
        "every 5 days between the 16th and 3rd in january", "every 5 days between the 16th and 3rd in december", "every 48 hours between the 20th and 10th",
        "every 7 days between the 20th and 10th at 9am", "every 2 days between the 20th and 10th between 10pm and 6am", "every 2 days between the 20th and 10th on monday",
        "every day between the 25th and 5th", "every month between the 25th and 5th in december", "every 2 weeks between the 25th and 5th",
        "every month on last day", "every month on last day in january", "every month on last day in june", "every month on last day in december at 11:30pm",
        "every month on day before last", "every month on last friday", "every month on last weekday", "every month on weekday nearest the 31st",
        "every 5 months on last day", "every 2 years on last day in december", "every 2 weeks on friday-monday", "every 2 weeks on friday,sunday", "every day at 9am"
    ];

    [Test]
    public void Strict_SaysThatTheYearIsTheProblem(
        [ValueSource(typeof(EveryScheduler), nameof(EveryScheduler.Names))] string scheduler, [ValueSource(nameof(Years))] string year, [Values(null, 30)] int? floor)
    {
        foreach (var phrase in Schedules.Select(schedule => $"{schedule} in year {year}"))
        {
            var result = EveryScheduler.Convert(phrase, scheduler, minInterval: floor is { } minutes ? TimeSpan.FromMinutes(minutes) : null);

            Assert.That(result, Is.TypeOf<ParseResult<string>.Error>(), phrase);
            var error = (ParseResult<string>.Error)result;
            Assert.That(error.Exception, Is.Null, phrase);
            Assert.That(error.Message, scheduler == "Quartz" ? Does.Contain($"{int.Parse(year)}").And.Contain("would never run") : Does.Contain("in the year").Or.Contain("cannot run on"), phrase);
        }

        // Nothing else is wrong with these
        foreach (var phrase in new[] { "every day at 9am", "every 2 weeks on friday,sunday", "every month on the 1st" }.Select(schedule => $"{schedule} in year {year}"))
        {
            var message = ((ParseResult<string>.Error)EveryScheduler.Convert(phrase, scheduler)).Message;
            Assert.That(
                message,
                scheduler != "Quartz" ? Does.Contain("cannot run only in the year").Or.Contain("cannot skip weeks")
                : year == "9999" ? Does.Contain("cannot plan as far ahead as the year 9999") : Does.Contain($"The year {int.Parse(year)} has passed"), phrase);
        }
    }

    [Test]
    public void Relaxed_LeavesOutTheYearAndSaysSo(
        [ValueSource(typeof(EveryScheduler), nameof(EveryScheduler.Names))] string scheduler, [ValueSource(nameof(Years))] string year)
    {
        foreach (var phrase in Schedules.Select(schedule => $"{schedule} in year {year}"))
        {
            var messages = EveryScheduler.Accept(phrase, scheduler, TranslationMode.Relaxed).Warnings.Where(warning => warning.Kind == ParseWarningKind.Adjusted).Select(warning => warning.Message);

            Assert.That(messages, Has.Some.Contains(year).Or.Some.Contains($"The year {int.Parse(year)} "), phrase);
        }
    }

    [Test]
    public void OtherZones_ChangeNothing([ValueSource(nameof(Years))] string year, [Values("Pacific/Auckland", "America/Phoenix", "Asia/Kolkata")] string user, [Values] TranslationMode mode)
    {
        foreach (var phrase in Schedules.Select(schedule => $"{schedule} in year {year}"))
        {
            ParseResult<string>[] results = [UnixConverting.Convert(phrase, user, mode: mode), NCrontabConverting.Convert(phrase, user, mode: mode), HangfireConverting.Convert(phrase, user, mode)];

            Assert.That(results.Select(result => result is ParseResult<string>.Success), Is.All.EqualTo(mode == TranslationMode.Relaxed), phrase);
            Assert.That(QuartzConverting.ConvertToTrigger(phrase, user, mode) is ParseResult<global::Quartz.TriggerBuilder<global::Quartz.IJob>>.Success, Is.EqualTo(mode == TranslationMode.Relaxed), phrase);
        }
    }
}
