using Quartz;
using System;

namespace HumanCron.Quartz;

/// <summary>
/// A Quartz schedule and when its trigger must start
/// </summary>
/// <param name="Schedule">A cron, recurrence or calendar interval schedule</param>
/// <param name="StartAt">
/// The time from which the schedule counts, or null when the phrase leaves it open. Then Quartz counts from the time
/// at which the trigger starts.
/// </param>
/// <param name="ShortestGap">Calculates the smallest gap between two runs, which is only needed with a minimum interval</param>
internal sealed record QuartzSchedulePlan(IScheduleBuilder Schedule, DateTimeOffset? StartAt, Func<TimeSpan> ShortestGap);
