using NodaTime;

namespace HumanCron.Tests.Engines;

/// <summary>Runs a cron expression through a real scheduler library.</summary>
public interface ICronEngine
{
    /// <summary>
    /// The first <paramref name="count"/> local fire times after <paramref name="from"/>, or fewer
    /// when the expression stops firing. Throws when the scheduler rejects the expression.
    /// </summary>
    IReadOnlyList<LocalDateTime> Next(string expression, DateTimeZone zone, Instant from, int count);
}
