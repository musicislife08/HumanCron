namespace HumanCron.Tests.Hangfire;

/// <summary>
/// Methods for recurring jobs. Hangfire only takes public ones.
/// </summary>
public sealed class SampleJob
{
    public static void Run()
    {
    }

    public static Task RunAsync() => Task.CompletedTask;

    public void RunOnInstance()
    {
    }

    public Task RunOnInstanceAsync() => Task.CompletedTask;
}
