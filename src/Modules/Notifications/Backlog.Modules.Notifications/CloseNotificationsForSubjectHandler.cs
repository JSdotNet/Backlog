using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;
using Backlog.Modules.Notifications.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications;

/// <summary>Closes every open notification this owner holds about the subject, under the gate; one that is
/// not closed this time stays as it was and is not counted.</summary>
public sealed class CloseNotificationsForSubjectHandler(
    INotificationRepository repository,
    NotificationsInstance instance,
    NotificationWriteGate gate,
    TimeProvider time) : ICommandHandler<CloseNotificationsForSubject.Command, Result<CloseNotificationsForSubject.Response>>
{
    public async Task<Result<CloseNotificationsForSubject.Response>> Handle(CloseNotificationsForSubject.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Subject);

        if (instance.IsViewer) return NotificationsInstance.ViewerOnly;

        var closed = await gate.RunAsync(async () =>
        {
            var count = 0;
            var me = instance.Me;
            foreach (var notification in await repository.ListOpenAsync(cancellationToken).ConfigureAwait(false))
            {
                if (notification.OwnerInstanceId != me || !notification.IsAbout(command.Subject)) continue;

                if (notification.CloseForSubject(command, me, time.GetUtcNow()) is not Ok) continue;

                await repository.SaveAsync(notification, cancellationToken).ConfigureAwait(false);
                count++;
            }

            return count;
        }, cancellationToken).ConfigureAwait(false);

        return new CloseNotificationsForSubject.Response(closed);
    }
}
