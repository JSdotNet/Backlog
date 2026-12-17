namespace Backlog.Modules.Sync.Adapters.Sessions;

/// <summary>
/// How far this device has got in each direction of the session exchange.
/// <paramref name="PushWatermark"/> is the highest <c>LastActivityAt</c> the service has accepted from
/// it, across every agent, never "now", which would step over a session that took a turn while a batch
/// was in flight. The cursor, owner and device read as
/// <see cref="Backlog.Modules.Sync.Adapters.TaskSyncState"/>'s.
/// <paramref name="KeepsOwnRecords"/> says the feed was read from its start since this device began
/// keeping its own records; false starts the pull over once.
/// </summary>
/// <remarks>Decision: local ADR 0005 §Session records</remarks>
public sealed record SessionSyncState(
    DateTimeOffset PushWatermark,
    string? PullCursor,
    Guid? OwnerId = null,
    Guid? DeviceId = null,
    bool KeepsOwnRecords = false);

/// <summary>
/// Where this device keeps its session-replication progress between runs, shaped as
/// <see cref="ITaskSyncStateStore"/>, without a <c>Clear</c> for the reason given there.
/// </summary>
/// <remarks>
/// Not the same store: two timers writing one file would rewind each other's watermark, and one
/// unreadable save would reset both.
/// </remarks>
public interface ISessionSyncStateStore
{
    /// <summary>Where this device has got to, or a state that has got nowhere —
    /// which is also what a store answers when the file it reads turns out to be
    /// unreadable. Starting over is the only recovery from a progress marker
    /// that cannot be read, and starting over is safe here.</summary>
    SessionSyncState Current { get; }

    /// <summary>Records the state, replacing what was there, and raises
    /// <see cref="Changed"/>. A store that cannot record it throws and leaves
    /// <see cref="Current"/> alone: a watermark that moved in memory but not on
    /// disk would skip everything between the two on the next run.</summary>
    void Save(SessionSyncState state);

    /// <summary>Where the progress is kept, for a settings screen to show.</summary>
    string StorePath { get; }

    /// <summary>Raised after <see cref="Save"/>.</summary>
    event Action? Changed;
}
