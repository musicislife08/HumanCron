using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Every value of the field: "*"
/// </summary>
internal sealed record AnyValue : CronField
{
    public override IReadOnlyList<int> Values(int min, int max) => Enumerable.Range(min, max - min + 1).ToList();
}
