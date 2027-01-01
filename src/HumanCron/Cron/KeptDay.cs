using System;
using System.Collections.Generic;

namespace HumanCron.Cron;

/// <summary>
/// A schedule that keeps its day on the server, because cron cannot move it to another one
/// </summary>
/// <param name="OnServer">When it runs, in the time of the server</param>
/// <param name="ForUser">When it runs, in the time of the user, apart from <paramref name="Late"/></param>
/// <param name="Late">Whole days that every run is later for the user. Zero unless the zones are about a day apart.</param>
/// <param name="Moves">Each time of day, also those that did not have to change</param>
internal sealed record KeptDay(CronSchedule OnServer, CronSchedule ForUser, TimeSpan Late, IReadOnlyList<KeptTime> Moves);
