namespace HumanCron.Tests.Documentation;

/// <summary>A table of a document</summary>
/// <param name="Line">The line of the header, counted from 1</param>
internal sealed record MarkdownTable(int Line, IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string>> Rows)
{
    public int Column(string header) => Headers.ToList().IndexOf(header);

    public bool Has(string header) => Column(header) >= 0;
}
