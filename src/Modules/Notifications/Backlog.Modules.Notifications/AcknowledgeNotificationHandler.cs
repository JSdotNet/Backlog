using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;
using Backlog.Modules.Notifications.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications;

/// <summary>Acknowledges the alert on this owner's own screen, under the gate.</summary>
public sealed class AcknowledgeNotificationHandler(
    INotificationRepository repository,
    NotificationsInstance instance,
    NotificationWriteGate gate,
    TimeProvider time) : ICommandHandler<AcknowledgeNotification.Command, Result>
{
    public Task<Result> Handle(AcknowledgeNotification.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (instance.IsViewer) return Task.FromResult(Result.Failure(NotificationsInstance.ViewerOnly));

        return GatedChange.UnderGateAsync(
            repository,
            gate,
            command.NotificationId,
            notification => notification.Acknowledge(instance.Me, time.GetUtcNow()),
            cancellationToken);
    }
}
