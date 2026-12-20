using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.Notifications;

namespace Backlog.Mobile.UI.Notifications;

/// <summary>
/// A pushed notification as the phone reads it (local ADR 0039, local ADR 0085 §11 decision Q1):
/// Sync's envelope (<see cref="NotificationPayload{TNotification}"/>) around the owner's
/// <see cref="NotificationSnapshot"/>, read as every reader takes a snapshot
/// (<see cref="NotificationSnapshot.WithOriginRead"/>).
/// </summary>
public static class PhoneNotificationPayloads
{
    /// <summary>The payload <paramref name="change"/> carries, or null for one this build cannot read.</summary>
    public static NotificationPayload<NotificationSnapshot>? Read(NotificationChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        var payload = NotificationPayloadJson.Read<NotificationSnapshot>(change);
        return payload?.Notification is { } notification ? payload with { Notification = notification.WithOriginRead() } : payload;
    }
}
