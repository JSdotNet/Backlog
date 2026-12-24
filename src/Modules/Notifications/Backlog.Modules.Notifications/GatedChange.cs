using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;
using Backlog.Modules.Notifications.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications;

/// <summary>One stored notification changed under the gate: loaded, changed by the aggregate, and saved
/// when the aggregate accepted the change. What the close and acknowledge handlers share.</summary>
internal static class GatedChange
{
    public static Task<Result> UnderGateAsync(
        INotificationRepository repository,
        NotificationWriteGate gate,
        Guid notificationId,
        Func<Notification, Result> change,
        CancellationToken cancellationToken) =>
        gate.RunAsync(async () =>
        {
            var notification = await repository.GetAsync(notificationId, cancellationToken).ConfigureAwait(false);
            if (notification is null) return Result.Failure(NotificationsErrors.NotFound(notificationId));

            var changed = change(notification);
            if (changed is Ok) await repository.SaveAsync(notification, cancellationToken).ConfigureAwait(false);

            return changed;
        }, cancellationToken);
}
