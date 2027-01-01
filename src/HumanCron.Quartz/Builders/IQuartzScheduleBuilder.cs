using HumanCron.Models;
using HumanCron.Models.Internal;

namespace HumanCron.Quartz;

/// <summary>
/// Builds Quartz.NET schedules from ScheduleSpec
/// </summary>
internal interface IQuartzScheduleBuilder
{
    /// <summary>
    /// Build the Quartz schedule that runs exactly when the specification says
    /// </summary>
    /// <param name="spec">The parsed schedule specification</param>
    /// <returns>The schedule and its start time, or an error when Quartz cannot run exactly this</returns>
    ParseResult<QuartzSchedulePlan> Build(ScheduleSpec spec);
}
