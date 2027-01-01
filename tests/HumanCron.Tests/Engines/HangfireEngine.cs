using System.Reflection;
using Hangfire;
using NodaTime;

namespace HumanCron.Tests.Engines;

/// <summary>
/// Hangfire's own parser. It is internal to Hangfire.Core, so reflection is the only way to run it.
/// Takes 5 fields, or 6 with seconds first.
/// </summary>
public sealed class HangfireEngine : ICronEngine
{
    private static readonly Assembly Core = typeof(RecurringJob).Assembly;
    private static readonly Type Expression = Core.GetTypes().Single(type => type.Name == "CronExpression");
    private static readonly Type Format = Core.GetTypes().Single(type => type.Name == "CronFormat");

    private static readonly MethodInfo Parse =
        Expression.GetMethod("Parse", [typeof(string), Format])
        ?? throw new MissingMethodException(Expression.FullName, "Parse");

    private static readonly MethodInfo NextOccurrence =
        Expression.GetMethod("GetNextOccurrence", [typeof(DateTimeOffset), typeof(TimeZoneInfo), typeof(bool)])
        ?? throw new MissingMethodException(Expression.FullName, "GetNextOccurrence");

    public IReadOnlyList<LocalDateTime> Next(string expression, DateTimeZone zone, Instant from, int count)
    {
        var fields = expression.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        var format = Enum.Parse(Format, fields == 6 ? "IncludeSeconds" : "Standard");
        var parsed = Parse.Invoke(null, BindingFlags.DoNotWrapExceptions, null, [expression, format], null);
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(zone.Id);

        var fireTimes = new List<LocalDateTime>();
        var after = from.ToDateTimeOffset();
        while (fireTimes.Count < count
               && NextOccurrence.Invoke(parsed, BindingFlags.DoNotWrapExceptions, null, [after, timeZone, false], null)
                   is DateTimeOffset next)
        {
            fireTimes.Add(Instant.FromDateTimeOffset(next).InZone(zone).LocalDateTime);
            after = next;
        }

        return fireTimes;
    }
}
