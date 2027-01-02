namespace HumanCron.Cron;

/// <summary>
/// What one field of cron text chooses
/// </summary>
/// <param name="Values">The values as they are written</param>
/// <param name="IsOpen">
/// Whether the field chooses nothing, because it is "*" or "?". That matters for the two kinds of days: "1-31" has the same
/// values, but it is a choice.
/// </param>
internal sealed record CronFieldValues(CronField Values, bool IsOpen);
