using HumanCron.Models.Internal;
using System.Collections.Generic;

namespace HumanCron.Cron;

/// <summary>
/// Why a schedule cannot be compiled, and what to write instead
/// </summary>
/// <param name="Problem">What failed, as a full sentence</param>
/// <param name="Lead">The words before the suggested phrase, such as "If that is fine, use"</param>
/// <param name="Alternatives">Schedules to suggest</param>
internal sealed record CompileRefusal(string Problem, string Lead, IReadOnlyList<ScheduleSpec> Alternatives)
{
    /// <summary>
    /// What the first alternative changes, as a full sentence that can follow the message of another problem.
    /// Without it, the alternative is never used there, because the user would not see what differs.
    /// </summary>
    public string? Note { get; init; }

    public static CompileRefusal WithoutSuggestion(string problem) => new(problem, "", []);
}
