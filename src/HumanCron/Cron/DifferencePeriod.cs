using NodaTime;

namespace HumanCron.Cron;

/// <summary>
/// A time in which the clocks of two zones stay the same distance apart
/// </summary>
/// <param name="Start">The first moment</param>
/// <param name="End">The moment the difference changes again</param>
/// <param name="Seconds">See <see cref="ZoneDifference.InSeconds"/></param>
internal sealed record DifferencePeriod(Instant Start, Instant End, int Seconds);
