namespace Backlog.Modules.Notifications.Contracts;

/// <summary>One notification as it stands, whole, or null when this instance holds none with that id.</summary>
public static class GetNotificationSnapshot
{
    public sealed record Query(Guid NotificationId);
}
