using System.Text.RegularExpressions;

namespace HumanCron.Tests.Documentation;

/// <summary>
/// A document of the repository, split into tables, code blocks and the lines that are neither
/// </summary>
internal sealed partial class MarkdownDocument
{
    public required IReadOnlyList<MarkdownTable> Tables { get; init; }

    public required IReadOnlyList<MarkdownCodeBlock> CodeBlocks { get; init; }

    public required IReadOnlyList<(int Line, string Text)> Prose { get; init; }

    public static MarkdownDocument Load(string name)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "HumanCron.slnx")))
        {
            folder = folder.Parent;
        }

        var root = folder ?? throw new DirectoryNotFoundException("The tests must run from inside the repository, to read its documents");
        return Parse(File.ReadAllLines(Path.Combine(root.FullName, name)));
    }

    /// <summary>The texts between backticks</summary>
    public static IReadOnlyList<string> CodeSpans(string text) => CodeSpan().Matches(text).Select(match => match.Groups[1].Value).ToList();

    private static MarkdownDocument Parse(IReadOnlyList<string> lines)
    {
        List<MarkdownTable> tables = [];
        List<MarkdownCodeBlock> blocks = [];
        List<(int, string)> prose = [];

        for (var index = 0; index < lines.Count; index++)
        {
            var start = index;
            if (lines[index].StartsWith("```", StringComparison.Ordinal))
            {
                while (++index < lines.Count && !lines[index].StartsWith("```", StringComparison.Ordinal))
                {
                }

                blocks.Add(new MarkdownCodeBlock(start + 1, lines[start][3..].Trim(), string.Join('\n', lines.Take(index).Skip(start + 1))));
            }
            else if (lines[index].StartsWith('|'))
            {
                while (index + 1 < lines.Count && lines[index + 1].StartsWith('|'))
                {
                    index++;
                }

                var rows = lines.Take(index + 1).Skip(start).Select(Cells).ToList();
                tables.Add(new MarkdownTable(start + 1, rows[0], rows.Skip(2).ToList()));
            }
            else
            {
                prose.Add((index + 1, lines[index]));
            }
        }

        return new MarkdownDocument { Tables = tables, CodeBlocks = blocks, Prose = prose };
    }

    private static IReadOnlyList<string> Cells(string row) => row.Trim().Trim('|').Split('|').Select(cell => cell.Trim()).ToList();

    [GeneratedRegex("`([^`]+)`")]
    private static partial Regex CodeSpan();
}
