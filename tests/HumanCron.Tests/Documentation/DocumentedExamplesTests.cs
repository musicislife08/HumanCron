using HumanCron.Parsing;
using NodaTime;
using System.Text.RegularExpressions;

namespace HumanCron.Tests.Documentation;

/// <summary>
/// Runs every phrase, cron and text in the documents, so that they always say what the library does.
///
/// Tables are read by their headers:
/// - "Phrase" has phrases. "Unix", "NCrontab", "Hangfire" and "Quartz" have what strict mode returns: cron text, "recurrence rule",
///   "calendar interval" or "refused". "Unix relaxed" and alike are the same in relaxed mode. "Warning" belongs to the column before it.
///   "Message" is the error of every scheduler. "Write instead" has phrases that every scheduler accepts that refuses the first one.
/// - "Text" has the phrase for the cron text in "Unix cron", "NCrontab cron", "Hangfire cron" or "Quartz cron", or "error: " and the message.
///   "Server" and "Reader" have time zones.
/// - Other headers must be one of <see cref="FreeHeaders"/>.
///
/// <see cref="DocumentedSample"/> checks the C# samples. Phrases in other text must work on at least one scheduler, or be in a table that says they are
/// refused. A long text in quotes must be a message of one of the samples.
///
/// NOT checked, so read these when something changes: statements in normal text ("it cannot run every 2 days"), the columns in <see cref="FreeHeaders"/>, tables
/// without phrases or cron, and the free comments that <see cref="DocumentedSample"/> lists. ARCHITECTURE.md and the release notes are not read at all.
/// </summary>
[TestFixture]
public partial class DocumentedExamplesTests
{
    private static readonly string[] Documents = ["README.md", "DSL-SPECIFICATION.md", "INTEGRATION.md"];

    /// <summary>Headers of columns that explain an example and are not checked</summary>
    private static readonly string[] FreeHeaders = ["Part", "Write", "Meaning", "Why"];

    private static IEnumerable<TestCaseData> Tables() =>
        from name in Documents
        from table in MarkdownDocument.Load(name).Tables
        where table.Has("Phrase") || table.Has("Text")
        select new TestCaseData(table).SetArgDisplayNames($"{name}:{table.Line}");

    private static IEnumerable<TestCaseData> Samples() =>
        from name in Documents
        from block in MarkdownDocument.Load(name).CodeBlocks
        where block.Language == "csharp"
        select new TestCaseData(block).SetArgDisplayNames($"{name}:{block.Line}");

    [TestCaseSource(nameof(Tables))]
    public void Table_SaysWhatHappens(object documented)
    {
        var table = (MarkdownTable)documented;
        Assert.That(table.Rows, Is.Not.Empty);
        Assert.That(table.Rows, Has.All.Count.EqualTo(table.Headers.Count), "A row has another number of cells than the header");

        var faults = table.Rows.SelectMany(row => table.Has("Phrase") ? CheckPhrases(table, row) : CheckCron(table, row)).ToList();
        Assert.That(faults, Is.Empty, string.Join('\n', faults));
    }

    [TestCaseSource(nameof(Samples))]
    public void Sample_SaysWhatHappens(object documented)
    {
        var faults = new DocumentedSample((MarkdownCodeBlock)documented).Faults;
        Assert.That(faults, Is.Empty, string.Join('\n', faults));
    }

    [Test]
    public void QuotedMessages_AreReal([ValueSource(nameof(Documents))] string name)
    {
        var document = MarkdownDocument.Load(name);
        var messages = document.CodeBlocks.Where(block => block.Language == "csharp").SelectMany(block => new DocumentedSample(block).Messages).ToList();
        var faults = document.Prose.SelectMany(line => QuotedMessage().Matches(line.Text).Select(quoted => (line.Line, Text: quoted.Groups["text"].Value)))
            .Where(quoted => !messages.Any(message => message == quoted.Text || message.EndsWith($": {quoted.Text}", StringComparison.Ordinal)))
            .Select(quoted => $"{name}:{quoted.Line}: no sample has the message \"{quoted.Text}\"").ToList();

        Assert.That(faults, Is.Empty, string.Join('\n', faults));
    }

    [Test]
    public void EveryExample_HasAFormThatIsChecked([ValueSource(nameof(Documents))] string name)
    {
        var document = MarkdownDocument.Load(name);
        var unread = document.Tables.Where(table => !table.Has("Phrase") && !table.Has("Text"))
            .Where(table => table.Rows.Any(row => row.Any(cell => MarkdownDocument.CodeSpans(cell).Any(IsPhrase))))
            .Select(table => $"{name}:{table.Line}: a table with phrases needs the header \"Phrase\"");
        var blocks = document.CodeBlocks.Where(block => block.Language is not ("csharp" or "bash"))
            .Select(block => $"{name}:{block.Line}: no check reads a block of \"{block.Language}\". Use csharp or bash, and put examples into a table");

        Assert.That(unread.Concat(blocks), Is.Empty);
        Assert.That(document.Tables.Count(table => table.Has("Phrase") || table.Has("Text")), Is.GreaterThan(0), "No table with examples");
    }

    [Test]
    public void PhrasesInTheText_Work([ValueSource(nameof(Documents))] string name)
    {
        var document = MarkdownDocument.Load(name);
        var refused = document.Tables.Where(table => table.Has("Phrase"))
            .SelectMany(table => table.Rows.SelectMany(row => MarkdownDocument.CodeSpans(row[table.Column("Phrase")]))).ToHashSet();
        var free = document.Tables.Where(table => !table.Has("Phrase") && !table.Has("Text"))
            .SelectMany(table => table.Rows.Select(row => (table.Line, Text: string.Join(' ', row))));

        var faults = document.Prose.Concat(free)
            .SelectMany(line => MarkdownDocument.CodeSpans(line.Text).Where(IsPhrase).Select(phrase => (line.Line, Phrase: phrase)))
            .Where(found => !refused.Contains(found.Phrase) && DocumentedScheduler.All.All(scheduler => scheduler.Convert(found.Phrase).Text is null))
            .Select(found => $"{name}:{found.Line}: \"{found.Phrase}\" is refused everywhere, and no table says so").ToList();

        Assert.That(faults, Is.Empty, string.Join('\n', faults));
    }

    private static IEnumerable<string> CheckPhrases(MarkdownTable table, IReadOnlyList<string> row)
    {
        var phrases = MarkdownDocument.CodeSpans(row[table.Column("Phrase")]);
        if (phrases.Count == 0)
        {
            yield return $"No phrase in \"{row[table.Column("Phrase")]}\"";
        }

        if (!table.Headers.Any(header => header is "Message" or "Write instead" || FindScheduler(header) is not null))
        {
            yield return "The table does not say what the phrases become";
        }

        foreach (var phrase in phrases)
        {
            DocumentedResult? last = null;
            foreach (var (header, cell) in table.Headers.Zip(row))
            {
                switch (header)
                {
                    case "Phrase":
                        break;

                    case "Warning":
                        if (last is null || last.Warning != cell.Replace("`", ""))
                        {
                            yield return $"{phrase}: the warning is \"{last?.Warning}\"";
                        }

                        break;

                    case "Message":
                        foreach (var scheduler in DocumentedScheduler.All)
                        {
                            if (scheduler.Convert(phrase).Error != cell.Replace("`", ""))
                            {
                                yield return $"{phrase}, {scheduler.Name}: {scheduler.Convert(phrase)}";
                            }
                        }

                        break;

                    case "Write instead":
                        foreach (var fault in CheckInstead(phrase, cell))
                        {
                            yield return fault;
                        }

                        break;

                    case var _ when FindScheduler(header) is { } scheduler:
                        last = scheduler.Convert(phrase, header.EndsWith(" relaxed") ? TranslationMode.Relaxed : TranslationMode.Strict);
                        if ((last.Text ?? "refused") != cell.Trim('`'))
                        {
                            yield return $"{phrase}, {header}: {last}";
                        }

                        break;

                    case var _ when !FreeHeaders.Contains(header):
                        yield return $"Unknown header \"{header}\"";
                        break;
                }
            }
        }
    }

    private static IEnumerable<string> CheckInstead(string phrase, string cell)
    {
        var refusing = DocumentedScheduler.All.Where(scheduler => scheduler.Convert(phrase).Text is null).ToList();
        if (refusing.Count == 0)
        {
            yield return $"{phrase}: no scheduler refuses it";
        }

        foreach (var instead in MarkdownDocument.CodeSpans(cell))
        {
            // Unix has the fewest features, so what works elsewhere may not work there
            foreach (var scheduler in refusing.Where(scheduler => scheduler != DocumentedScheduler.Unix && scheduler.Convert(instead).Text is null))
            {
                yield return $"{instead}, {scheduler.Name}: {scheduler.Convert(instead)}";
            }
        }
    }

    private static IEnumerable<string> CheckCron(MarkdownTable table, IReadOnlyList<string> row)
    {
        var header = table.Headers.SingleOrDefault(name => name.EndsWith(" cron"));
        if (header is null || FindScheduler(header[..^" cron".Length]) is not { } scheduler)
        {
            yield return "A table with texts needs one column such as \"Unix cron\"";
            yield break;
        }

        foreach (var unknown in table.Headers.Where(name => name != header && name is not ("Text" or "Server" or "Reader" or "Warning") && !FreeHeaders.Contains(name)))
        {
            yield return $"Unknown header \"{unknown}\"";
        }

        var server = Zone("Server");
        var result = scheduler.ToText(row[table.Column(header)].Trim('`'), server, table.Has("Reader") ? Zone("Reader") : server);
        var text = row[table.Column("Text")];
        if (text != (result.Text is null ? $"error: {result.Error}" : $"`{result.Text}`"))
        {
            yield return $"{row[table.Column(header)]}: {result}";
        }

        if (table.Has("Warning") && row[table.Column("Warning")] != result.Warning)
        {
            yield return $"{row[table.Column(header)]}: the warning is \"{result.Warning}\"";
        }

        DateTimeZone Zone(string name) => table.Has(name) ? DateTimeZoneProviders.Tzdb[row[table.Column(name)].Trim('`')] : DateTimeZone.Utc;
    }

    private static DocumentedScheduler? FindScheduler(string header) =>
        DocumentedScheduler.All.SingleOrDefault(scheduler => header == scheduler.Name || header == $"{scheduler.Name} relaxed");

    private static bool IsPhrase(string text) => PhraseStart().IsMatch(text);

    [GeneratedRegex("^(every|on) [a-z0-9]")]
    private static partial Regex PhraseStart();

    [GeneratedRegex("\"(?<text>[A-Z][^\"]{29,})\"")]
    private static partial Regex QuotedMessage();
}
