namespace Backlog.Modules.Notifications.Contracts;

/// <summary>
/// Where a notification a publisher polls stands (<c>.devbook/domain/notifications/features.md#publishing-a-notification</c>),
/// read without the gate every change passes through: a poll never waits behind a reply being accepted.
/// Refused for an unknown id (<c>notification.not_found</c>) and on a viewer
/// (<c>notifications.viewer_only</c>).
/// </summary>
public static class GetNotificationStatus
{
    public sealed record Query(Guid NotificationId);
}
