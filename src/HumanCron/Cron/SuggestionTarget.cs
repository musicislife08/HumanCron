using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Where a phrase is going to run, so that messages only suggest phrases that work there
/// </summary>
/// <param name="Dialect">The cron text it becomes, or null when the target is not known</param>
/// <param name="CanRun">
/// Whether the target accepts a phrase, with the same time zones and options as the refused one
/// </param>
internal sealed record SuggestionTarget(CronDialect? Dialect, Func<string, bool> CanRun)
{
    /// <summary>
    /// A target that is not known and takes every suggestion
    /// </summary>
    public static readonly SuggestionTarget Any = new(null, _ => true);

    /// <summary>
    /// The name at the start of a sentence
    /// </summary>
    public string Name => Dialect?.Name ?? "This scheduler";

    public bool HasNthWeekday => Dialect?.HasNthWeekday ?? true;

    public bool HasSpecialDays => Dialect?.HasSpecialDays ?? true;

    public bool RunsUnevenIntervals => Dialect?.RunsUnevenIntervals ?? false;

    /// <summary>
    /// The phrases that work, for a message: "every day" or "every week" in quotes. Null when none does.
    /// </summary>
    public string? Quote(params IEnumerable<string> phrases)
    {
        var working = phrases.Where(CanRun).Select(phrase => $"\"{phrase}\"").ToList();
        return working.Count == 0 ? null : string.Join(" or ", working);
    }
}
