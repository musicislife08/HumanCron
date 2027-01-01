using HumanCron.Models.Internal;
using HumanCron.Utilities;
using System;
using System.Linq;

namespace HumanCron.Cron.Relaxed;

/// <summary>
/// "every 30 minutes between 9am and 5pm" must not run at 5:30pm, but cron only knows whole hours
/// </summary>
internal static class WindowRelaxer
{
    public static RelaxedWindow Relax(Draft draft, CronDialect dialect)
    {
        var schedule = draft.Build();
        if (draft.Spec is not { EndsOnTheHour: true, HourStart: { } start, HourEnd: { } end } spec ||
            !schedule.Hours.Values(0, 23).Contains(end) ||
            (schedule.Minutes.Values(0, 59)[^1] == 0 && schedule.Seconds.Values(0, 59)[^1] == 0))
        {
            return new RelaxedWindow(schedule, null);
        }

        var closing = PhraseText.Time(new TimeOnly(end, 0));
        var problem = $"{dialect.Name} cannot stop at {closing}, because it can only stop at the end of an hour.";
        if (start != end)
        {
            return new RelaxedWindow((draft with { Spec = spec with { HourEnd = (end + 23) % 24 } }).Build(), problem);
        }

        // "between 9am and 9am" is one moment. When nothing runs then, the whole hour is the closest.
        var runsAtTheMoment = schedule.Minutes.Values(0, 59)[0] == 0 && schedule.Seconds.Values(0, 59)[0] == 0;
        return new RelaxedWindow(
            runsAtTheMoment ? schedule with { Minutes = new ValueList([0]), Seconds = new ValueList([0]) } : schedule, problem);
    }
}
