namespace Backlog.Modules.Sync.Abstractions.Services;

/// <summary>
/// What the Sessions context may ask of the session exchange's loop (local ADR 0085 §11): Sync
/// declares it and answers it over the loop, and the Sessions adapters answer the Sessions pane's
/// <c>ISessionRecordPublisher</c> over it, so neither side sees the other. A head without session
/// replication registers none.
/// </summary>
public interface ISessionSyncTrigger
{
    /// <summary>
    /// Sends every one of this machine's records again on the next cycle. False when sync is off,
    /// so nothing was asked for; true when the cycle was asked for.
    /// </summary>
    bool RepublishAll();
}
