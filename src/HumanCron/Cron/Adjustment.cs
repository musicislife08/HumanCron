using HumanCron.Models;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// How a schedule differs from the phrase. Written after the last change, so that it says what really runs.
/// </summary>
/// <param name="Problems">Why each change was needed, as full sentences. Empty when it runs exactly when the phrase says.</param>
/// <param name="Runs">When it runs in the end, in the user's time, to follow "This runs"</param>
internal sealed record Adjustment(IReadOnlyList<string> Problems, string Runs)
{
    /// <summary>
    /// One for each change
    /// </summary>
    public IReadOnlyList<ParseWarning> Warnings =>
        Problems.Select(problem => new ParseWarning(ParseWarningKind.Adjusted, $"{problem} This runs {Runs}.")).Distinct().ToList();

    /// <summary>
    /// All changes in one text, or null when there are none
    /// </summary>
    public string? Summary => Problems.Count == 0 ? null : $"{string.Join(' ', Problems.Distinct())} This runs {Runs}.";
}
