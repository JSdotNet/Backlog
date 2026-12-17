using System.Text.Json;

namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// This device's replication progress, as one small JSON file in plaintext: neither the watermark nor
/// the cursor is a secret. A file that cannot be read reads as "got nowhere" rather than as an error.
/// </summary>
/// <remarks>
/// Not in <c>backlog.db</c>, which holds the person's work, and not in workspace settings, whose root
/// may be synced to another device that would then skip its own unpushed work.
/// </remarks>
/// <remarks>Rule: .devbook/domain/sync/requirements.md#requirement-sync-progress-belongs-to-one-owner-and-device</remarks>
public sealed class FileTaskSyncStateStore : ITaskSyncStateStore
{
    /// <summary>Where a device that has never synced starts. The minimum instant
    /// rather than null, so the push predicate is a plain comparison with no case
    /// for "no watermark yet" — and so a first run asks for everything, which is
    /// exactly what a device that has pushed nothing owes the replica.</summary>
    private static readonly TaskSyncState Nowhere = new(DateTimeOffset.MinValue, null);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _path;

    public FileTaskSyncStateStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        _path = path;

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        Current = Read();
    }

    public event Action? Changed;

    public TaskSyncState Current { get; private set; }

    public string StorePath => _path;

    /// <summary>Writes, then adopts. In that order for the reason
    /// <see cref="DpapiDeviceCredentialStore.Save"/> uses it: a write that fails
    /// throws and leaves <see cref="Current"/> as it was, so the run does not
    /// carry a watermark the next run will not find.</summary>
    public void Save(TaskSyncState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        File.WriteAllText(_path, JsonSerializer.Serialize(state, JsonOptions));

        Current = state;
        Changed?.Invoke();
    }

    private TaskSyncState Read()
    {
        try
        {
            if (!File.Exists(_path)) return Nowhere;

            return JsonSerializer.Deserialize<TaskSyncState>(File.ReadAllText(_path), JsonOptions) ?? Nowhere;
        }
        catch (Exception ex) when (ex is IOException
            or UnauthorizedAccessException
            or JsonException
            or ArgumentException)
        {
            return Nowhere;
        }
    }
}
