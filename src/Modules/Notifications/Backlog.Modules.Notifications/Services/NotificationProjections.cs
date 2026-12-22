using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;

namespace Backlog.Modules.Notifications.Services;

/// <summary>A notification as each reader takes it: the screens' view, the exchange's snapshot and a
/// publisher's status. What the notice carries, and what a read port must answer the same as for the
/// rows it reads.</summary>
internal static class NotificationProjections
{
    public static NotificationView View(Notification n) => new(
        n.Id,
        n.OwnerInstanceId,
        n.Source,
        n.Subject,
        n.Kind,
        n.Severity,
        n.Title,
        n.Summary,
        n.BodyMarkdown,
        n.AnswerSpec,
        n.DeepLink,
        n.IsPrivate,
        n.CreatedAt,
        n.State,
        n.SettledAt,
        n.CloseReason,
        n.Answer,
        n.Origin,
        n.Actions,
        n.Images.Count == 0 ? null : n.Images,
        n.AcknowledgedFromDeviceId);

    public static NotificationSnapshot Snapshot(Notification n) => new(
        n.Id,
        n.OwnerInstanceId,
        n.Source,
        n.Subject,
        n.Kind,
        n.Severity,
        n.Title,
        n.Summary,
        n.BodyMarkdown,
        n.AnswerSpec,
        n.DeepLink,
        n.IsPrivate,
        n.CreatedAt,
        n.State,
        n.SettledAt,
        n.CloseReason,
        n.Answer,
        n.Origin,
        n.Images.Count == 0 ? null : n.Images,
        n.AcknowledgedFromDeviceId);

    public static NotificationStatus Status(Notification n) => new(
        n.Id,
        n.Source,
        n.Subject,
        n.Kind,
        n.State,
        n.CloseReason,
        n.Answer);
}
