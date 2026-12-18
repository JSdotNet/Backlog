using Backlog.Modules.Sync.DomainModels;

namespace Backlog.Modules.Sync.Ports;

/// <summary>
/// The realtime channel that tells an owner's desktops to pull the notification exchange now,
/// carrying the kind of change and nothing of it (local ADR 0039 §4). Implemented outside,
/// beside <see cref="INotificationReplica"/>, so the module names no service.
/// <para>
/// One group per owner, the owner from the caller's validated token, so a device is only
/// ever handed a connection to its own owner's group.
/// </para>
/// </summary>
public interface INotificationNudgeChannel
{
    /// <summary>
    /// A client access URL that joins the calling device to its owner's group and allows it
    /// nothing else, or <see langword="null"/> when this host runs without a channel — the
    /// desktop then keeps polling. A channel that exists but cannot mint one just now throws
    /// <see cref="SyncReplicaException"/> with <c>SyncErrorCodes.NudgeUnavailable</c>, so the
    /// desktop retries soon rather than taking it for "no channel".
    /// </summary>
    Task<Uri?> GetClientAccessUrlAsync(OwnerScope scope, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tells every connected device of <paramref name="owner"/> to pull. Best effort: an
    /// implementation that cannot reach its service logs and returns, because the write that
    /// caused the nudge has already landed and must not be reported as failed.
    /// </summary>
    /// <param name="owner">Whose devices to nudge.</param>
    /// <param name="kind">One of <c>NotificationNudgeKinds</c>.</param>
    /// <param name="cancellationToken">The request's own token.</param>
    Task PublishAsync(OwnerId owner, string kind, CancellationToken cancellationToken = default);
}
