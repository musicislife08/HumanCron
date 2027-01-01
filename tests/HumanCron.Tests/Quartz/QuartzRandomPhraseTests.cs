using HumanCron.Tests.Converters;
using NodaTime;
using NodaTime.TimeZones;
using Quartz;
using Quartz.Extensibility;

namespace HumanCron.Tests.Quartz;

/// <summary>
/// Random phrases in all three forms: the trigger runs at the times an independent calculation gives
/// </summary>
[TestFixture]
[ByHand]
public class QuartzRandomPhraseTests
{
    private const int Phrases = 800;

    [TestCase("America/New_York")]
    [TestCase("America/Phoenix")]
    [TestCase("Asia/Kolkata")]
    [TestCase("Australia/Sydney")]
    [TestCase("Australia/Adelaide")]
    [TestCase("Australia/Lord_Howe")]
    [TestCase("America/Santiago")]
    [TestCase("Africa/Cairo")]
    [TestCase("Asia/Beirut")]
    public void Trigger_RunsWhenThePhraseSays(string zoneId)
    {
        var zone = DateTimeZoneProviders.Tzdb[zoneId];
        var random = new Random(20270105);
        Dictionary<Type, int> forms = new() { [typeof(ICronTrigger)] = 0, [typeof(IRecurrenceTrigger)] = 0, [typeof(ICalendarIntervalTrigger)] = 0 };

        for (var i = 0; i < Phrases; i++)
        {
            var phrase = RandomPhrase.Create(random);

            // Full seconds, because Quartz has no smaller unit
            var now = Instant.FromUtc(2027, 1, 1, 12, 0) + NodaTime.Duration.FromSeconds(random.Next(90 * 86400));
            if (random.Next(3) > 0 && zone.GetZoneIntervals(now, now + NodaTime.Duration.FromDays(300)).Skip(1).ToList() is { Count: > 0 } changes)
            {
                // Around a clock change, where the first run is hardest
                now = random.GetItems<ZoneInterval>(changes.ToArray(), 1)[0].Start + NodaTime.Duration.FromSeconds(random.Next(-86400, 7200));
            }

            // At least 14 months, with both clock changes. Long enough for several runs of longer intervals, but not
            // until December 31, 2037, when .NET wrongly believes that the clocks change in New York.
            var end = now + NodaTime.Duration.FromDays(phrase.Unit is "months" or "years" ? 3600 : 430);
            var expected = phrase.Runs(now, end, zone);
            if (phrase.Year is not null && phrase.Runs(now, now + NodaTime.Duration.FromDays(800), zone).Count == 0)
            {
                Assert.That(QuartzConverting.Refuse(phrase.Text, user: zoneId, now: now), Does.Contain("would never run"), phrase.Text);
                continue;
            }

            var trigger = QuartzConverting.AcceptTrigger(phrase.Text, zoneId, now);
            var form = forms.Keys.Single(type => type.IsInstanceOfType(trigger));
            forms[form]++;

            var actual = QuartzConverting.Runs(trigger).TakeWhile(run => run <= end).ToList();
            var difference = Enumerable.Range(0, Math.Max(expected.Count, actual.Count))
                .FirstOrDefault(index => index >= expected.Count || index >= actual.Count || expected[index] != actual[index], -1);
            Assert.That(
                actual.FirstOrDefault(now), Is.GreaterThanOrEqualTo(phrase.CountsFromTheTrigger ? now - NodaTime.Duration.FromHours(1) : now), phrase.Text);
            Assert.That(
                difference, Is.EqualTo(-1),
                $"'{phrase.Text}' from {now.InZone(zone)} as {form.Name}: expected {Describe(expected)}, but Quartz runs {Describe(actual)}");

            string Describe(IReadOnlyList<Instant> runs) => difference >= 0 && difference < runs.Count ? $"{runs[difference].InZone(zone)}" : "nothing";
        }

        Assert.That(forms.Values, Is.All.GreaterThan(Phrases / 20));
    }
}
