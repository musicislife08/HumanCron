using System.Collections.Generic;

namespace HumanCron.Cron;

/// <summary>
/// One part of a schedule, such as the minutes. Keeps the written form, so that "0-30/5" stays a step and
/// "9,12,15" stays a list. Renderers can always fall back to <see cref="Values"/>.
/// </summary>
internal abstract record CronField
{
    /// <summary>
    /// The values this field runs at, sorted and without repeats
    /// </summary>
    /// <param name="min">The smallest value of the field: 0, or 1 for days and months</param>
    /// <param name="max">The largest value of the field: 59, 23, 31 or 12</param>
    public abstract IReadOnlyList<int> Values(int min, int max);
}
