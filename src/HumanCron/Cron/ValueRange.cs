namespace HumanCron.Cron;

/// <summary>
/// A range of values in a field. When the start is after the end, it continues past the end of the field: hours 22 to 6.
/// </summary>
/// <param name="Start">The first value</param>
/// <param name="End">The last value</param>
internal sealed record ValueRange(int Start, int End);
