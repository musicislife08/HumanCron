using HumanCron.Models;
using HumanCron.Parsing;
using HumanCron.Tests.Matrix;

namespace HumanCron.Tests.Converters;

/// <summary>
/// A refusal only suggests what Hangfire can run
/// </summary>
[TestFixture]
public class HangfireSuggestionTests
{
    [TestCaseSource(typeof(PhraseCombinations), nameof(PhraseCombinations.Intervals))]
    [ByHand]
    public void EverySuggestion_Converts(string interval) =>
        SuggestionSweep.Check(PhraseCombinations.StartingWith(interval), phrase => HangfireConverting.Convert(phrase));

    [Test]
    public void EverySuggestionForTextNotUnderstood_Converts([Values] TranslationMode mode) => Assert.That(
        SuggestionSweep.Check(SuggestionSweep.Misunderstood, phrase => HangfireConverting.Convert(phrase, mode: mode)), Is.GreaterThan(15));

    [Test]
    [ByHand]
    public void EverySuggestion_StaysAboveTheFloor()
    {
        var phrases = PhraseCombinations.Intervals.SelectMany(interval => PhraseCombinations.Clauses.Select(clause => $"{interval} {clause}"))
            .Concat(SuggestionSweep.Misunderstood);

        Assert.That(
            SuggestionSweep.Check(phrases, phrase => HangfireConverting.Convert(phrase, minInterval: TimeSpan.FromMinutes(30))),
            Is.GreaterThan(100));
    }

    [TestCase("every 2 days in year 2027", "Hangfire cannot run only in the year 2027. It has no years, so every schedule repeats each year.")]
    [TestCase("every 45 seconds", """Hangfire cannot run something every 45 seconds, because it starts counting again each minute. The closest it can run is "every minute".""")]
    public void Refusal_Says(string phrase, string message) => Assert.That(HangfireConverting.Refuse(phrase), Is.EqualTo(message));

    [TestCase("every month on monday", """Which Monday of the month? Try "every month on 1st monday" or "every month on last monday".""")]
    [TestCase("every month on weekdays", """Which weekday of the month? Try "every month on last weekday" or "every month on weekday nearest the 1st".""")]
    [TestCase("every month on monday at 9am in june",
        """Which Monday of the month? Try "every month on 1st monday in june at 9am" or "every month on last monday in june at 9am".""")]
    public void WhichWeekday_OffersTheSpecialDays(string phrase, string message) =>
        Assert.That(HangfireConverting.Refuse(phrase), Is.EqualTo(message));
}
