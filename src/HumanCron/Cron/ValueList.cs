using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Single values: "0", "9,12,15,18". Also holds ranges that continue past the end of the field, because
/// not every scheduler reads those: hours 22 to 6 are 0 to 6, 22 and 23.
/// </summary>
/// <param name="Listed">The values, at least one</param>
internal sealed record ValueList(IReadOnlyList<int> Listed) : CronField
{
    public override IReadOnlyList<int> Values(int min, int max) => Listed.Distinct().Order().ToList();

    // Records compare lists by reference, so the values are compared here.
    public bool Equals(ValueList? other) => other is not null && Listed.SequenceEqual(other.Listed);

    public override int GetHashCode() => Listed.Aggregate(0, HashCode.Combine);
}
