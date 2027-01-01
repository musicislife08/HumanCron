using HumanCron.Models.Internal;
using System.Collections.Generic;

namespace HumanCron.Cron;

/// <summary>
/// Why a schedule cannot be compiled, and what to write instead
/// </summary>
/// <param name="Problem">What failed, as a full sentence</param>
/// <param name="Lead">The words before the suggested phrase, such as "If that is fine, use"</param>
/// <param name="Alternatives">
/// Schedules to suggest. One that is refused itself is replaced by its own first alternative.
/// </param>
internal sealed record CompileRefusal(string Problem, string Lead, IReadOnlyList<ScheduleSpec> Alternatives)
{
    /// <summary>
    /// True when each alternative leaves out something the phrase says. The message explains that, so these
    /// alternatives must not appear under the message of another problem.
    /// </summary>
    public bool LeavesOutAPart { get; init; }

    public static CompileRefusal WithoutSuggestion(string problem) => new(problem, "", []);
}
