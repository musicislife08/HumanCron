using HumanCron.Cron.Days;
using HumanCron.Models.Internal;

namespace HumanCron.Cron.Relaxed;

/// <summary>
/// Days that a scheduler could run instead of the ones a phrase asks for
/// </summary>
/// <param name="Day">The days</param>
/// <param name="Month">The months, when they are fewer than the phrase has. Otherwise null.</param>
internal sealed record DayCandidate(DayRule Day, MonthSpecifier? Month = null);
