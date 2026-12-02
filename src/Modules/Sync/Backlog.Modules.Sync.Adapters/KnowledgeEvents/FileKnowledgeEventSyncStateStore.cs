using System.Text.Json;

namespace Backlog.Modules.Sync.Adapters.KnowledgeEvents;

/// <summary>
/// This device's knowledge event replication progress, as one small JSON file beside the other
/// feeds' — plaintext, per-installation, and never under the workspace root, for the reasons
/// <see cref="FileTaskSyncStateStore"/> gives. A file that cannot be read reads as "got
/// nowhere", and starting over is safe: every copy lands on the version it already wrote.
/// </summary>
public sealed class FileKnowledgeEventSyncStateStore : IKnowledgeEventSyncStateStore
{
    private static readonly KnowledgeEventSyncState Nowhere = new(DateTimeOffset.MinValue, null);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _path;
    private readonly Lock _write = new();

    public FileKnowledgeEventSyncStateStore(string path)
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

    public KnowledgeEventSyncState Current { get; private set; }

    public string StorePath => _path;

    /// <summary>Writes, then adopts, so a write that fails leaves <see cref="Current"/> as it
    /// was.</summary>
    public void Save(KnowledgeEventSyncState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        lock (_write) Write(state);

        Changed?.Invoke();
    }

    public KnowledgeEventSyncState Update(Func<KnowledgeEventSyncState, KnowledgeEventSyncState> change)
    {
        ArgumentNullException.ThrowIfNull(change);

        KnowledgeEventSyncState next;

        lock (_write)
        {
            var held = Current;
            next = change(held);
            if (ReferenceEquals(next, held)) return held;

            Write(next);
        }

        Changed?.Invoke();
        return next;
    }

    private void Write(KnowledgeEventSyncState state)
    {
        File.WriteAllText(_path, JsonSerializer.Serialize(state, JsonOptions));
        Current = state;
    }

    private KnowledgeEventSyncState Read()
    {
        try
        {
            if (!File.Exists(_path)) return Nowhere;

            return JsonSerializer.Deserialize<KnowledgeEventSyncState>(File.ReadAllText(_path), JsonOptions) ?? Nowhere;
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
