using System.Reflection;

namespace HumanCron.Tests.Hangfire;

/// <summary>
/// Sends every call on one of Hangfire's storage interfaces to <see cref="RecordingJobStorage"/>
/// </summary>
internal class RecordingStorageProxy : DispatchProxy
{
    /// <summary>Takes the method name and the arguments</summary>
    public Func<string, object?[], object?> Handle { get; set; } = (method, _) => throw new NotSupportedException(method);

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Handle(targetMethod!.Name, args ?? []);
}
