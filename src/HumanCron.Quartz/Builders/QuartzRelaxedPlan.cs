using HumanCron.Cron;
using HumanCron.Models;

namespace HumanCron.Quartz;

/// <summary>
/// The closest schedule that Quartz can run
/// </summary>
/// <param name="Plan">The schedule, with the warnings that it would also have in strict mode</param>
/// <param name="Adjustment">What differs from the phrase</param>
internal sealed record QuartzRelaxedPlan(ParseResult<QuartzSchedulePlan>.Success Plan, Adjustment Adjustment);
