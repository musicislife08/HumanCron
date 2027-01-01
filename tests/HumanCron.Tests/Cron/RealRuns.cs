using HumanCron.Cron;
using HumanCron.Tests.Engines;
using NodaTime;
using System.Collections.Concurrent;

namespace HumanCron.Tests.Cron;

/// <summary>
/// When a scheduler's own engine runs a cron text: the dates of 28 years, and the times of one day
/// </summary>
/// <param name="Dates">The dates with a run</param>
/// <param name="Times">The times on each of them</param>
internal sealed record RealRuns(IReadOnlyList<DateOnly> Dates, IReadOnlyList<TimeOnly> Times)
{
    // Tests run at the same time, and each distinct cron text has to run only once
    private static readonly ConcurrentDictionary<(string Cron, bool IsNCrontab), Lazy<RealRuns>> Cache = [];

    public static RealRuns Of(string cron, CronDialect dialect) =>
        Cache.GetOrAdd((cron, dialect == CronDialect.NCrontab), _ => new Lazy<RealRuns>(() => Run(cron, dialect))).Value;

    private static RealRuns Run(string cron, CronDialect dialect)
    {
        var fields = cron.Split(' ');
        string[] time = fields[..^3];
        string[] days = fields[^3..];
        var midnight = string.Join(' ', time.Select(_ => "0"));
        var end = AskedPhrase.Last.ToDateTime(TimeOnly.MaxValue);

        return new RealRuns(
            [.. Run($"{midnight} {string.Join(' ', days)}", dialect, LocalDateTime.FromDateTime(end)).Select(run => run.Date.ToDateOnly())],
            [.. Run($"{string.Join(' ', time)} * * *", dialect, new LocalDateTime(2000, 1, 1, 23, 59, 59)).Select(run => run.TimeOfDay.ToTimeOnly())]);
    }

    private static IReadOnlyList<LocalDateTime> Run(string cron, CronDialect dialect, LocalDateTime end)
    {
        ICronEngine engine = dialect == CronDialect.NCrontab ? new NCrontabEngine() : new HangfireEngine();
        List<LocalDateTime> runs = [];
        var from = new LocalDateTime(1999, 12, 31, 23, 59, 59).InUtc().ToInstant();
        while (true)
        {
            var next = engine.Next(cron, DateTimeZone.Utc, from, 500);
            runs.AddRange(next.TakeWhile(run => run <= end));
            if (next.Count < 500 || next[^1] > end)
            {
                return runs;
            }

            from = next[^1].InUtc().ToInstant();
        }
    }
}
