using HumanCron.Cron.Days;

namespace HumanCron.Cron.Relaxed;

/// <summary>
/// Days that the scheduler can write and that occur in every year
/// </summary>
/// <param name="Rule">The days</param>
/// <param name="Problem">Why they had to change, as a full sentence, or null when they did not</param>
internal sealed record RelaxedDay(DayRule Rule, string? Problem);
