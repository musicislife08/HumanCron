using HumanCron.Cron.Days;
using HumanCron.Models.Internal;
using System.Collections.Generic;

namespace HumanCron.Cron.Relaxed;

/// <summary>
/// A phrase on its way to a schedule that the scheduler can run
/// </summary>
/// <param name="Spec">The phrase with the changes so far</param>
/// <param name="Day">The days it runs on, when no phrase has words for them. Otherwise null.</param>
/// <param name="Problems">Why each change was needed, as full sentences</param>
internal sealed record Draft(ScheduleSpec Spec, DayRule? Day, IReadOnlyList<string> Problems)
{
    public Draft Because(string problem) => this with { Problems = [.. Problems, problem] };

    public CronSchedule Build()
    {
        var schedule = CronScheduleBuilder.Build(Spec);
        return Day is null ? schedule : schedule with { Day = Day };
    }
}
