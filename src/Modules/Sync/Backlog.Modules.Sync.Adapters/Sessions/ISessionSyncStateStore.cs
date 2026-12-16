namespace Backlog.Modules.Sync.Adapters.Sessions;

/// <summary>
/// How far this device has got in each direction of the session exchange.
/// <para>
/// <paramref name="PushWatermark"/> is the highest <c>LastActivityAt</c> this device has had
/// accepted. <strong>Advanced to what was accepted and never to "now"</strong>: a session that
/// took a turn while a batch was in flight would otherwise be stepped over and never sent.
/// One instant across every agent, since a session's stamp is a wall-clock reading.
/// </para>
/// <para>
/// <paramref name="PullCursor"/> is the service's own cursor, opaque here; null means "from
/// the beginning".
/// </para>
/// <para>
/// <paramref name="OwnerId"/> and <paramref name="DeviceId"/> say whose progress this is, as
/// <see cref="Backlog.Modules.Sync.Adapters.TaskSyncState"/> keeps them; null reads as "differs".
/// <paramref name="KeepsOwnRecords"/> says the feed has been read from its start since this
/// device began keeping its own records; false starts the pull over once.
/// </para>
/// </summary>
public sealed record SessionSyncState(
    DateTimeOffset PushWatermark,
    string? PullCursor,
    Guid? OwnerId = null,
    Guid? DeviceId = null,
    bool KeepsOwnRecords = false);

/// <summary>
/// Where this device keeps its session-replication progress between runs.
/// <para>
/// The same shape as <see cref="ITaskSyncStateStore"/>, and deliberately <strong>not the same
/// store</strong>: two timers writing one file would rewind each other's watermark, and one
/// unreadable save would reset both, so task sync would stop because session sync did.
/// <c>SyncClientRegistration.AddSessionSyncStores</c> puts both files in one folder.
/// </para>
/// <para>
/// There is no <c>Clear</c>, for the reason <see cref="ITaskSyncStateStore"/> gives: forgetting
/// is a <c>Save</c> of a null cursor or <see cref="DateTimeOffset.MinValue"/>, and a record sent
/// twice lands on the document it already wrote.
/// </para>
/// </summary>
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
