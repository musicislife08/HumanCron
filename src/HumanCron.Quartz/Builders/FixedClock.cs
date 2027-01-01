using NodaTime;

namespace HumanCron.Quartz;

/// <summary>
/// A clock that stands still, to calculate a start time from another time than now
/// </summary>
internal sealed class FixedClock(Instant now) : IClock
{
    public Instant GetCurrentInstant() => now;
}
