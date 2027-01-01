using HumanCron.Utilities;
using System.Collections.Generic;

namespace HumanCron.Cron;

/// <summary>
/// Values in even steps: "*/15" is (0, null, 15), "9-17" is (9, 17, 1), "0-30/5" is (0, 30, 5)
/// </summary>
/// <param name="Start">The first value</param>
/// <param name="End">The last value allowed, never before the start. Null when the step runs to the end of the field.</param>
/// <param name="Interval">The distance between values, at least 1</param>
internal sealed record Step(int Start, int? End, int Interval) : CronField
{
    public override IReadOnlyList<int> Values(int min, int max) =>
        RangeValues.Expand(Start, End ?? max, Interval, max + 1);
}
