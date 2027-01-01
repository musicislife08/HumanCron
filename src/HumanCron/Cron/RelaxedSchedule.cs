using HumanCron.Models;
using System.Collections.Generic;

namespace HumanCron.Cron;

/// <summary>
/// The closest schedule that a scheduler can run
/// </summary>
/// <param name="Schedule">When it runs. <see cref="CronRenderer"/> can write it for that scheduler.</param>
/// <param name="Warnings">
/// What differs from the phrase, one for each change. Empty when it runs exactly when the phrase says. Dates that the
/// schedule still skips are not included: <see cref="SkippedDateDetector"/> finds them in <paramref name="Schedule"/>.
/// </param>
internal sealed record RelaxedSchedule(CronSchedule Schedule, IReadOnlyList<ParseWarning> Warnings);
