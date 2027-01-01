using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Quartz;

namespace HumanCron.Tests.Quartz;

/// <summary>
/// Builds a <see cref="ScheduleSpec"/> and asserts that Quartz accepts it, for tests that do not start with a phrase
/// </summary>
internal static class QuartzBuilding
{
    public static QuartzSchedulePlan Accept(this QuartzScheduleBuilder builder, ScheduleSpec spec)
    {
        var result = builder.Build(spec);

        Assert.That(result, Is.TypeOf<ParseResult<QuartzSchedulePlan>.Success>(), $"{result}");
        return ((ParseResult<QuartzSchedulePlan>.Success)result).Value;
    }
}
