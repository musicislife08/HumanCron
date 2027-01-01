using HumanCron.Models;
using HumanCron.Parsing;
using HumanCron.Tests.Matrix;

namespace HumanCron.Tests.Converters;

/// <summary>
/// A refusal only suggests what Unix cron can run
/// </summary>
[TestFixture]
public class UnixSuggestionTests
{
    [TestCaseSource(typeof(PhraseCombinations), nameof(PhraseCombinations.Intervals))]
    public void EverySuggestion_Converts(string interval) =>
        SuggestionSweep.Check(PhraseCombinations.StartingWith(interval), phrase => UnixConverting.Convert(phrase));

    [Test]
    public void EverySuggestionForTextNotUnderstood_Converts([Values] TranslationMode mode) => Assert.That(
        SuggestionSweep.Check(SuggestionSweep.Misunderstood, phrase => UnixConverting.Convert(phrase, mode: mode)), Is.GreaterThan(15));

    [TestCase("America/Chicago", "America/Phoenix")]
    [TestCase("America/Phoenix", "UTC")]
    [TestCase("Asia/Kolkata", "UTC")]
    public void EverySuggestion_ConvertsInTheSameZones(string user, string server)
    {
        var phrases = PhraseCombinations.Intervals.SelectMany(interval => PhraseCombinations.Clauses.Select(clause => $"{interval} {clause}"))
            .Concat(SuggestionSweep.Misunderstood);

        Assert.That(SuggestionSweep.Check(phrases, phrase => UnixConverting.Convert(phrase, user, server)), Is.GreaterThan(100));
    }

    // A part that Unix lacks is the real reason, also when the interval does not fit
    [TestCase("every 7 seconds", "Unix cron cannot use seconds. It can only start a job on the full minute.")]
    [TestCase("every 5 months on 3rd friday", "Unix cron cannot run on the 3rd Friday of the month. It only knows dates, such as the 15th, and weekdays, such as every Friday.")]
    [TestCase("every year on last day", "Unix cron cannot run on the last day of the month. It only knows dates, such as the 15th, and weekdays, such as every Friday.")]
    [TestCase("every 2 days in year 2027", "Unix cron cannot run only in the year 2027. It has no years, so every schedule repeats each year.")]
    [TestCase("every 5 months", """Unix cron cannot run something every 5 months, because it starts counting again each year. If that is fine, use "every month on the 1st in january,june,november".""")]
    [TestCase("every monday between the 8th and 14th at 9am",
        """
        "between the 8th and 14th" and "monday" both say which day to run, and schedulers disagree about what that means. Use only one of them, for example "every day between the 8th and 14th at 9am" or "every monday at 9am".
        """)]
    public void Refusal_Says(string phrase, string message) => Assert.That(UnixConverting.Refuse(phrase), Is.EqualTo(message));

    [TestCase("every month on monday",
        """Which Monday of the month? Unix cron cannot pick one. It can run on a date instead, for example "every month on the 1st".""")]
    [TestCase("every month on weekdays",
        """Which weekday of the month? Unix cron cannot pick one. It can run on a date instead, for example "every month on the 1st".""")]
    [TestCase("every month on monday in june",
        """Which Monday of the month? Unix cron cannot pick one. It can run on a date instead, for example "every month on the 1st in june".""")]
    [TestCase("every year on weekdays in june",
        "\"on weekdays\" does not say which day of the year. Unix cron cannot pick one. It can run on a date instead, for example \"every year on the 1st in june\".")]
    [TestCase("every 5 months on monday", "Which Monday of the month? Unix cron cannot pick one.")]
    [TestCase("every year on monday",
        "\"on monday\" does not say which day of the year. Unix cron cannot pick one. It can run on a date instead, for example \"every year on january 1st\".")]
    public void WhichWeekday_IsStillAskedButNotOffered(string phrase, string message) =>
        Assert.That(UnixConverting.Refuse(phrase, reason: ParseErrorReason.NotUnderstood), Is.EqualTo(message));

    [Test]
    public void WhichWeekdayInRelaxedMode_IsNotOfferedEither() =>
        Assert.That(
            UnixConverting.Refuse("every month on monday", mode: TranslationMode.Relaxed),
            Is.EqualTo("\"every month\" and \"on monday\" do not say which monday to run on, and Unix cron cannot pick one."));
}
