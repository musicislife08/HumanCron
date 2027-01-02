using HumanCron.Cron.Days;

namespace HumanCron.Cron;

/// <summary>
/// What one of the two day fields chooses
/// </summary>
/// <param name="Rule">The days</param>
/// <param name="IsOpen">Whether it chooses nothing, so that only the other field counts. See <see cref="CronFieldValues"/>.</param>
internal sealed record CronDayChoice(DayRule Rule, bool IsOpen);
