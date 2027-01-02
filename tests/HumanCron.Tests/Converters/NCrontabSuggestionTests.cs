using HumanCron.Models;
using HumanCron.Parsing;
using HumanCron.Tests.Matrix;

namespace HumanCron.Tests.Converters;

/// <summary>
/// A refusal only suggests what NCrontab can run
/// </summary>
[TestFixture]
public class NCrontabSuggestionTests
{
    [TestCaseSource(typeof(PhraseCombinations), nameof(PhraseCombinations.Intervals))]
    [ByHand]
    public void EverySuggestion_Converts(string interval) =>
        SuggestionSweep.Check(PhraseCombinations.StartingWith(interval), phrase => NCrontabConverting.Convert(phrase));

    [Test]
    public void EverySuggestionForTextNotUnderstood_Converts([Values] TranslationMode mode) => Assert.That(
        SuggestionSweep.Check(SuggestionSweep.Misunderstood, phrase => NCrontabConverting.Convert(phrase, mode: mode)), Is.GreaterThan(15));

    [TestCase("America/Chicago", "America/Phoenix")]
    [TestCase("America/Phoenix", "UTC")]
    [TestCase("Asia/Kolkata", "UTC")]
    [ByHand]
    public void EverySuggestion_ConvertsInTheSameZones(string user, string server)
    {
        var phrases = PhraseCombinations.Intervals.SelectMany(interval => PhraseCombinations.Clauses.Select(clause => $"{interval} {clause}"))
            .Concat(SuggestionSweep.Misunderstood);

        Assert.That(SuggestionSweep.Check(phrases, phrase => NCrontabConverting.Convert(phrase, user, server)), Is.GreaterThan(100));
    }

    // NCrontab can pick the 1st Friday, so the message must not say that it only knows every Friday
    [TestCase("every month on last friday", "NCrontab cannot run on the last Friday of the month. It only knows dates, such as the 15th, and weekdays, such as every Friday or the 1st Friday of the month.")]
    [TestCase("every month on last day", "NCrontab cannot run on the last day of the month. It only knows dates, such as the 15th, and weekdays, such as every Friday or the 1st Friday of the month.")]
    [TestCase("every month on weekday nearest the 15th", "NCrontab cannot run on the weekday nearest the 15th. It only knows dates, such as the 15th, and weekdays, such as every Friday or the 1st Friday of the month.")]
    [TestCase("every 2 days in year 2027", "NCrontab cannot run only in the year 2027. It has no years, so every schedule repeats each year.")]
    public void Refusal_Says(string phrase, string message) => Assert.That(NCrontabConverting.Refuse(phrase), Is.EqualTo(message));

    [TestCase("every month on monday", """Which Monday of the month? Try "every month on 1st monday".""")]
    [TestCase("every month on weekdays", """Which weekday of the month? NCrontab cannot pick one. It can run on a date instead, for example "every month on the 1st".""")]
    [TestCase("every month on weekdays at 9am in june", """Which weekday of the month? NCrontab cannot pick one. It can run on a date instead, for example "every month on the 1st in june at 9am".""")]
    public void WhichWeekday_OffersOnlyWhatWorks(string phrase, string message) =>
        Assert.That(NCrontabConverting.Refuse(phrase), Is.EqualTo(message));
}
