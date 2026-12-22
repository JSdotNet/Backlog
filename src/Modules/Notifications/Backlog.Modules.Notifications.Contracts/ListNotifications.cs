namespace Backlog.Modules.Notifications.Contracts;

/// <summary>What the owner's screens list: every open notification, and every one settled in the last
/// <see cref="NotificationView.SettledWindow"/>, newest first. A notification the store holds but this build
/// cannot read is left out.</summary>
/// <remarks>Term: .devbook/domain/notifications/context.md#owner-screens</remarks>
public static class ListNotifications
{
    public sealed record Query;
}
