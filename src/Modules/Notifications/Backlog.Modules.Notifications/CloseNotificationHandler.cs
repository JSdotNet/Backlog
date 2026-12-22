using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;
using Backlog.Modules.Notifications.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications;

/// <summary>Closes the notification under the gate.</summary>
public sealed class CloseNotificationHandler(
    INotificationRepository repository,
    NotificationsInstance instance,
    NotificationWriteGate gate,
    TimeProvider time) : ICommandHandler<CloseNotification.Command, Result>
{
    public Task<Result> Handle(CloseNotification.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (instance.IsViewer) return Task.FromResult(Result.Failure(NotificationsInstance.ViewerOnly));

        return GatedChange.UnderGateAsync(
            repository,
            gate,
            command.NotificationId,
            notification => notification.Close(instance.Me, command.Reason, time.GetUtcNow()),
            cancellationToken);
    }
}
