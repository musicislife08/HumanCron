using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Utilities;

/// <summary>
/// The values a range such as minutes, hours or days really runs at
/// </summary>
internal static class RangeValues
{
    /// <summary>
    /// Values from start to end in steps, sorted. A range whose start is after its end continues in the
    /// next hour or day: 45 to 15 in steps of 10 is 5, 15, 45, 55.
    /// </summary>
    /// <param name="start">The first value</param>
    /// <param name="end">The last value allowed</param>
    /// <param name="step">The distance between values, at least 1</param>
    /// <param name="cycle">The number of values in the field, counted from 0: 60 for minutes, 24 for hours</param>
    public static IReadOnlyList<int> Expand(int start, int end, int step, int cycle)
    {
        var last = end < start ? end + cycle : end;
        SortedSet<int> values = [];
        for (var value = start; value <= last; value += step)
        {
            values.Add(value % cycle);
        }

        return values.ToList();
    }
}
