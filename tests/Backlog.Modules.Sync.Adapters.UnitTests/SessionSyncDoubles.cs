using Backlog.Modules.Sync.Adapters.Sessions;

namespace Backlog.Modules.Sync.Adapters.UnitTests;

/// <summary>
/// The session-sync progress port with no file behind it, recording every state it
/// was handed. The order of the saves is the assertion in more than one test — a
/// cursor saved after each page rather than once at the end is the whole difference
/// between a pull that resumes and one that restarts, and a watermark that advanced
/// after a failed batch is a record lost for good.
/// </summary>
internal sealed class InMemorySessionSyncStateStore : ISessionSyncStateStore
{
    public InMemorySessionSyncStateStore(SessionSyncState? initial = null) =>
        Current = initial ?? new SessionSyncState(DateTimeOffset.MinValue, null);

    public event Action? Changed;

    public SessionSyncState Current { get; private set; }

    public List<SessionSyncState> Saved { get; } = [];

    public string StorePath => "in memory";

    public void Save(SessionSyncState state)
    {
        Current = state;
        Saved.Add(state);
        Changed?.Invoke();
    }
}
