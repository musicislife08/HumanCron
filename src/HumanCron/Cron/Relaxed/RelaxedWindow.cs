namespace HumanCron.Cron.Relaxed;

/// <summary>
/// A schedule that ends when its window of hours does
/// </summary>
/// <param name="Schedule">When it runs</param>
/// <param name="Problem">Why the last hour had to change, as a full sentence, or null when it did not</param>
internal sealed record RelaxedWindow(CronSchedule Schedule, string? Problem);
