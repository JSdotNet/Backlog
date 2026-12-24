namespace Backlog.Modules.Notifications.Contracts;

/// <summary>The accepted answer to a question, or null while it has none. Refused for an unknown id
/// (<c>notification.not_found</c>) and on a viewer.</summary>
public static class GetNotificationAnswer
{
    public sealed record Query(Guid NotificationId);
}
