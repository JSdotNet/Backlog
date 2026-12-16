using System.Text.Json;

namespace Backlog.Modules.Sync.Adapters.Sessions;

/// <summary>
/// This device's session-replication progress, as one small JSON file.
/// <para>
/// Plaintext, since neither value is a secret, and its own file beside the task one
/// (<see cref="ISessionSyncStateStore"/>), never in <c>backlog.db</c> or workspace
/// settings, for the reasons <see cref="FileTaskSyncStateStore"/> gives.
/// </para>
/// <para>
/// A file that cannot be read reads as "got nowhere" rather than as an error:
/// starting over is safe, since a re-pushed record lands on the document it already wrote.
/// </para>
/// </summary>
public sealed class FileSessionSyncStateStore : ISessionSyncStateStore
{
    /// <summary>Where a device that has never synced sessions starts. The minimum
    /// instant rather than null, so the push predicate is a plain comparison with
    /// no case for "no watermark yet" — and so a first run offers every session on
    /// the machine, which is what a device that has pushed nothing owes the
    /// replica.</summary>
    private static readonly SessionSyncState Nowhere = new(DateTimeOffset.MinValue, null);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _path;

    public FileSessionSyncStateStore(string path)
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

    public SessionSyncState Current { get; private set; }

    public string StorePath => _path;

    /// <summary>Writes, then adopts. In that order for the reason
    /// <see cref="FileTaskSyncStateStore.Save"/> uses it: a write that fails
    /// throws and leaves <see cref="Current"/> as it was, so the run does not
    /// carry a watermark the next run will not find.</summary>
    public void Save(SessionSyncState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        File.WriteAllText(_path, JsonSerializer.Serialize(state, JsonOptions));

        Current = state;
        Changed?.Invoke();
    }

    private SessionSyncState Read()
    {
        try
        {
            if (!File.Exists(_path)) return Nowhere;

            return JsonSerializer.Deserialize<SessionSyncState>(File.ReadAllText(_path), JsonOptions) ?? Nowhere;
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
