namespace HumanCron.Tests.Matrix;

/// <summary>
/// Phrases that are understood, but leave open when to run. The message of every scheduler asks for it.
/// </summary>
[TestFixture]
public class MissingDetailTests
{
    private static IEnumerable<TestCaseData> Rows() => PhraseRows.MissingDetail.Select(row => new TestCaseData(row[0], row[1..]).SetArgDisplayNames(row[0]));

    [TestCaseSource(nameof(Rows))]
    public void EveryScheduler_AsksForIt(string phrase, string[] parts)
    {
        foreach (var scheduler in EveryScheduler.Names)
        {
            var message = EveryScheduler.Refuse(phrase, scheduler);
            Assert.That(parts.Where(part => !message.Contains(part, StringComparison.Ordinal)), Is.Empty, $"{scheduler}: {message}");
        }
    }
}
