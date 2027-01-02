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
    // Tests run at the same time, and many cron texts share their days or their times. Each of these has to run only once.
    private static readonly ConcurrentDictionary<(string Days, bool IsNCrontab), Lazy<IReadOnlyList<DateOnly>>> AllDates = [];
    private static readonly ConcurrentDictionary<(string Time, bool IsNCrontab), Lazy<IReadOnlyList<TimeOnly>>> AllTimes = [];

    public static RealRuns Of(string cron, CronDialect dialect)
    {
        var fields = cron.Split(' ');
        var time = string.Join(' ', fields[..^3]);
        var days = string.Join(' ', fields[^3..]);
        var midnight = dialect == CronDialect.NCrontab ? "0 0 0" : "0 0";
        var end = LocalDateTime.FromDateTime(AskedPhrase.Last.ToDateTime(TimeOnly.MaxValue));

        return new RealRuns(
            AllDates.GetOrAdd((days, dialect == CronDialect.NCrontab), _ => new Lazy<IReadOnlyList<DateOnly>>(
                () => [.. Run($"{midnight} {days}", dialect, end).Select(run => run.Date.ToDateOnly())])).Value,
            AllTimes.GetOrAdd((time, dialect == CronDialect.NCrontab), _ => new Lazy<IReadOnlyList<TimeOnly>>(
                () => [.. Run($"{time} * * *", dialect, new LocalDateTime(2000, 1, 1, 23, 59, 59)).Select(run => run.TimeOfDay.ToTimeOnly())])).Value);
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
