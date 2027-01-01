using System;

namespace HumanCron.Parsing;

/// <summary>
/// The parts of a schedule a clause can fill in. Each part can be filled only once per phrase.
/// </summary>
[Flags]
internal enum ScheduleParts
{
    None = 0,
    Interval = 1,
    Weekday = 2,
    Time = 4,
    Minutes = 8,
    Hours = 16,
    Day = 32,
    Month = 64,
    Year = 128
}
