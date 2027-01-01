using HumanCron.Parsing;
using HumanCron.Tests.Matrix;

namespace HumanCron.Tests.Converters;

/// <summary>
/// A refusal only suggests what Quartz can run, with any of its three kinds of schedules
/// </summary>
[TestFixture]
public class QuartzSuggestionTests
{
    [TestCaseSource(typeof(PhraseCombinations), nameof(PhraseCombinations.Intervals))]
    public void EverySuggestion_Converts(string interval) =>
        SuggestionSweep.Check(PhraseCombinations.StartingWith(interval), phrase => QuartzConverting.Convert(phrase));

    [Test]
    public void EverySuggestionForTextNotUnderstood_Converts([Values] TranslationMode mode) => Assert.That(
        SuggestionSweep.Check(SuggestionSweep.Misunderstood, phrase => QuartzConverting.Convert(phrase, mode: mode)), Is.GreaterThan(15));

    [Test]
    public void EverySuggestion_StaysAboveTheFloor()
    {
        var phrases = PhraseCombinations.Intervals.SelectMany(interval => PhraseCombinations.Clauses.Select(clause => $"{interval} {clause}"))
            .Concat(SuggestionSweep.Misunderstood);

        Assert.That(
            SuggestionSweep.Check(phrases, phrase => QuartzConverting.Convert(phrase, minInterval: TimeSpan.FromMinutes(30))),
            Is.GreaterThan(50));
    }

    [TestCase(
        "every 45 minutes on monday",
        """Quartz can run something every 45 minutes, but not together with "on monday". It can do that when it starts counting again each hour. If that is fine, use "every 45 minutes between 0 and 59 of each hour on monday".""")]
    [TestCase(
        "every 90 minutes on monday",
        """Quartz can run something every 90 minutes, but not together with "on monday". The closest it can run is "every 2 hours on monday".""")]
    [TestCase(
        "every 10 days on monday",
        """Quartz cannot combine "every 10 days" with "on monday", because both say which day to run.""")]
    [TestCase(
        "every 2 years on february 29",
        """Quartz cannot run something every 2 years on february 29, because it fails in a year without that date. The closest it can run is "every year on february 29th".""")]
    [TestCase(
        "every 1000 years",
        """Quartz plans about 100 years ahead, so "every 1000 years" would run only once.""")]
    [TestCase("every 2 weeks on monday in year 1900", "The year 1900 has passed, so this would never run.")]
    [TestCase("every day in year 9999", "Quartz cannot plan as far ahead as the year 9999, so this would never run.")]
    [TestCase("every year on january 4 in year 2027", "No time is left in 2027 that fits this schedule, so this would never run.")]
    public void Refusal_Says(string phrase, string message) => Assert.That(QuartzConverting.Refuse(phrase), Is.EqualTo(message));

    /// <summary>Quartz does what cron cannot, so no message may say otherwise</summary>
    [Test]
    public void EveryPlainInterval_IsAcceptedOrTooLong()
    {
        foreach (var unit in new[] { "seconds", "minutes", "hours", "days", "weeks", "months", "years" })
        {
            foreach (var interval in new[] { 2, 7, 13, 45, 59, 61, 90, 99 })
            {
                QuartzConverting.Accept($"every {interval} {unit}");
            }
        }
    }
}
