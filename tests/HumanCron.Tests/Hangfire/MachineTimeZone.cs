namespace HumanCron.Tests.Hangfire;

/// <summary>
/// Moves this process to another time zone until it is disposed. Works on Linux and macOS, where .NET reads TZ.
/// </summary>
internal sealed class MachineTimeZone : IDisposable
{
    private const string Variable = "TZ";

    private readonly string? _original = Environment.GetEnvironmentVariable(Variable);

    public MachineTimeZone(string id)
    {
        Set(id);
        if (TimeZoneInfo.Local.Id != id)
        {
            Dispose();
            throw new InvalidOperationException($"Could not change the time zone of this process to {id}");
        }
    }

    public void Dispose() => Set(_original);

    private static void Set(string? id)
    {
        Environment.SetEnvironmentVariable(Variable, id);
        TimeZoneInfo.ClearCachedData();
    }
}
