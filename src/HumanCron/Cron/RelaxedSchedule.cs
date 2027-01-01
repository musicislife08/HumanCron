using HumanCron.Cron.Relaxed;
using HumanCron.Models;
using System.Collections.Generic;

namespace HumanCron.Cron;

/// <summary>
/// The closest schedule that a scheduler can run
/// </summary>
/// <param name="Schedule">When it runs. <see cref="CronRenderer"/> can write it for that scheduler.</param>
/// <param name="Problems">
/// What differs from the phrase and why, one for each change. Empty when it runs exactly when the phrase says. Dates that
/// the schedule still skips are not included: <see cref="SkippedDateDetector"/> finds them in <paramref name="Schedule"/>.
/// </param>
/// <param name="NamesMidnight">Whether the phrase names a time, so that midnight is worth a word</param>
internal sealed record RelaxedSchedule(CronSchedule Schedule, IReadOnlyList<string> Problems, bool NamesMidnight)
{
    /// <summary>
    /// The warnings when nothing else changes the schedule, such as another time zone
    /// </summary>
    public IReadOnlyList<ParseWarning> Warnings => new Adjustment(Problems, ScheduleDescription.Describe(Schedule, NamesMidnight)).Warnings;
}
