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
    [ByHand]
    public void EverySuggestion_Converts(string interval) =>
        SuggestionSweep.Check(PhraseCombinations.StartingWith(interval), phrase => UnixConverting.Convert(phrase));

    [Test]
    public void EverySuggestionForTextNotUnderstood_Converts([Values] TranslationMode mode) => Assert.That(
        SuggestionSweep.Check(SuggestionSweep.Misunderstood, phrase => UnixConverting.Convert(phrase, mode: mode)), Is.GreaterThan(15));

    [TestCase("America/Chicago", "America/Phoenix")]
    [TestCase("America/Phoenix", "UTC")]
    [TestCase("Asia/Kolkata", "UTC")]
    [ByHand]
    public void EverySuggestion_ConvertsInTheSameZones(string user, string server)
    {
        var phrases = PhraseCombinations.Intervals.SelectMany(interval => PhraseCombinations.Clauses.Select(clause => $"{interval} {clause}"))
            .Concat(SuggestionSweep.Misunderstood);

        Assert.That(SuggestionSweep.Check(phrases, phrase => UnixConverting.Convert(phrase, user, server)), Is.GreaterThan(100));
    }

    // A part that Unix lacks is the real reason, also when the interval does not fit
    [TestCase("every 7 seconds", "Unix cron cannot use seconds. It can only start a job on the full minute.")]
    [TestCase("every 5 months on 3rd friday", "Unix cron cannot run on the 3rd Friday of the month. It only knows dates, such as the 15th, and weekdays, such as every Friday.")]
    [TestCase("every year on last day", """
        "every year" and "on last day" do not say which month to run in. Use for example "every year on last day in december" or "every year on last day in january".
        """)]
    [TestCase("every month on last day", "Unix cron cannot run on the last day of the month. It only knows dates, such as the 15th, and weekdays, such as every Friday.")]
    [TestCase("every 2 days in year 2027", "Unix cron cannot run only in the year 2027. It has no years, so every schedule repeats each year.")]
    [TestCase("every 5 months", """Unix cron cannot run something every 5 months, because it starts counting again each year. If that is fine, use "every month on the 1st in january,june,november".""")]
    [TestCase("every 7 days on monday between the 1st and 15th",
        """
        "between the 1st and 15th of each month" and "monday" both say which day to run, and schedulers disagree about what that means. Use only one of them, for example "every 7 days between the 1st and 15th of each month" or "every monday".
        """)]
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
    [TestCase("every month on monday at 9am",
        """Which Monday of the month? Unix cron cannot pick one. It can run on a date instead, for example "every month on the 1st at 9am".""")]
    // Not "every weekdays"
    [TestCase("every weekday between 10pm and 6am",
        "The time between 10pm and 6am goes past midnight, but Unix cron only runs on the days that the phrase chooses. It would run every hour from 12am to 6am and " +
        "from 10pm to 11pm, every Monday to Friday. If that is fine, use \"every weekday at hours 0-6,22,23\".")]
    [TestCase("every year on weekdays in june",
        "\"on weekdays\" does not say which day of the year. Unix cron cannot pick one. It can run on a date instead, for example \"every year on june 1st\".")]
    [TestCase("every 5 months on monday", "Which Monday of the month? Unix cron cannot pick one.")]
    [TestCase("every year on monday",
        "\"on monday\" does not say which day of the year. Unix cron cannot pick one. It can run on a date instead, for example \"every year on january 1st\".")]
    public void WhichWeekday_IsStillAskedButNotOffered(string phrase, string message) =>
        Assert.That(UnixConverting.Refuse(phrase), Is.EqualTo(message));

    [Test]
    public void WhichWeekdayInRelaxedMode_IsChosen() =>
        Assert.That(UnixConverting.Accept("every month on monday", mode: TranslationMode.Relaxed).Value, Is.EqualTo("0 0 1 * *"));
}
