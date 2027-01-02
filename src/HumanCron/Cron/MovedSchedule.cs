using System;
using System.Collections.Generic;

namespace HumanCron.Cron;

/// <summary>
/// A schedule in the server's time zone, and what it means for the user
/// </summary>
/// <param name="OnServer">When it runs, in the time of the server</param>
/// <param name="ForUser">When it runs, in the time of the user, apart from <paramref name="Late"/></param>
/// <param name="Late">
/// How much later every run is than <paramref name="ForUser"/> says, negative when it is earlier. Zero unless the clocks of
/// the two zones differ by a part of an hour or minute that cron cannot follow.
/// </param>
/// <param name="Problems">What differs from the schedule before the move and why, one for each change</param>
internal sealed record MovedSchedule(CronSchedule OnServer, CronSchedule ForUser, TimeSpan Late, IReadOnlyList<string> Problems);
