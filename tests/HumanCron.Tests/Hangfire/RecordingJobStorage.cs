using Hangfire;
using Hangfire.Storage;
using System.Reflection;

namespace HumanCron.Tests.Hangfire;

/// <summary>
/// Keeps recurring jobs in memory exactly as Hangfire saves them, so that tests run Hangfire's real code.
/// Becomes the current storage until it is disposed.
/// </summary>
internal sealed class RecordingJobStorage : JobStorage, IDisposable
{
    private const string KeyPrefix = "recurring-job:";

    private readonly Dictionary<string, Dictionary<string, string>> _hashes = [];

    public RecordingJobStorage() => Current = this;

    /// <summary>The saved fields of each job, by job id</summary>
    public IReadOnlyDictionary<string, Dictionary<string, string>> Jobs =>
        _hashes.ToDictionary(hash => hash.Key[KeyPrefix.Length..], hash => hash.Value);

    public override IMonitoringApi GetMonitoringApi() => throw new NotSupportedException();

    public override IStorageConnection GetConnection() => CreateProxy<IStorageConnection>();

    public void Dispose() => Current = null!;

    private T CreateProxy<T>() where T : class
    {
        var proxy = DispatchProxy.Create<T, RecordingStorageProxy>();
        ((RecordingStorageProxy)(object)proxy).Handle = Handle;
        return proxy;
    }

    private object? Handle(string method, object?[] arguments) => method switch
    {
        nameof(IStorageConnection.AcquireDistributedLock) => CreateProxy<IDisposable>(),
        nameof(IStorageConnection.CreateWriteTransaction) => CreateProxy<IWriteOnlyTransaction>(),
        nameof(IStorageConnection.GetAllEntriesFromHash) => _hashes.GetValueOrDefault((string)arguments[0]!),
        nameof(IStorageConnection.SetRangeInHash) => Save((string)arguments[0]!, (IEnumerable<KeyValuePair<string, string>>)arguments[1]!),
        nameof(IWriteOnlyTransaction.AddToSet) or nameof(IWriteOnlyTransaction.Commit) or nameof(IDisposable.Dispose) => null,
        _ => throw new NotSupportedException(method)
    };

    private object? Save(string key, IEnumerable<KeyValuePair<string, string>> fields)
    {
        var hash = _hashes.TryGetValue(key, out var existing) ? existing : _hashes[key] = [];
        foreach (var (name, value) in fields)
        {
            hash[name] = value;
        }

        return null;
    }
}
