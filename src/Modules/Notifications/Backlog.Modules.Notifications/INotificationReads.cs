using Backlog.Modules.Notifications.Contracts;

namespace Backlog.Modules.Notifications;

/// <summary>
/// The read side of the notifications this owner holds (local ADR 0085 §6): what the queries project, read
/// off the stored rows without building the aggregate. Answered in <c>Storage/</c> by the same store that
/// keeps the rows, so a read sees every write the moment it is stored.
/// </summary>
public interface INotificationReads
{
    /// <summary>Where one notification stands, or null when none has that id.</summary>
    Task<NotificationStatus?> GetStatusAsync(Guid notificationId, CancellationToken cancellationToken = default);

    /// <summary>One notification whole, or null when none has that id.</summary>
    Task<NotificationSnapshot?> GetSnapshotAsync(Guid notificationId, CancellationToken cancellationToken = default);

    /// <summary>Every Open notification, whole, oldest first.</summary>
    Task<IReadOnlyList<NotificationSnapshot>> ListOpenSnapshotsAsync(CancellationToken cancellationToken = default);

    /// <summary>Every Open notification, and every one stored at or after <paramref name="settledSince"/>
    /// in any other state, as a screen reads it, newest first.</summary>
    Task<IReadOnlyList<NotificationView>> ListViewsAsync(DateTimeOffset settledSince, CancellationToken cancellationToken = default);

    /// <summary>The id of every notification in any state but Open, last written at or after
    /// <paramref name="settledSince"/>, in no set order; empty for none. An id-only read: no
    /// document is parsed.</summary>
    Task<IReadOnlyList<Guid>> ListSettledIdsSinceAsync(DateTimeOffset settledSince, CancellationToken cancellationToken = default);
}
