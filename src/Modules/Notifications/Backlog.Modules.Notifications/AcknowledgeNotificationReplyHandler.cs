using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;
using Backlog.Modules.Notifications.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications;

/// <summary>A viewer's acknowledgement, under the same gate as every reply, so two devices racing to dismiss
/// one alert are taken in turn: the first settles it, the second finds it Acknowledged and is taken with
/// nothing stored. There is no answer to hand over.</summary>
public sealed class AcknowledgeNotificationReplyHandler(
    INotificationRepository repository,
    NotificationsInstance instance,
    NotificationWriteGate gate,
    TimeProvider time) : ICommandHandler<AcknowledgeNotificationReply.Command, Result>
{
    public Task<Result> Handle(AcknowledgeNotificationReply.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var acknowledgement = command.Acknowledgement ?? throw new ArgumentException("An acknowledgement is required.", nameof(command));

        if (instance.IsViewer) return Task.FromResult(Result.Failure(NotificationsInstance.ViewerOnly));

        return gate.RunAsync(async () =>
        {
            var notification = await repository.GetAsync(acknowledgement.NotificationId, cancellationToken).ConfigureAwait(false);
            if (notification is null) return Result.Failure(NotificationsErrors.NotFound(acknowledgement.NotificationId));

            var wasOpen = notification.IsOpen;
            var taken = notification.Acknowledge(acknowledgement, instance.Me, time.GetUtcNow());
            if (taken is Ok && wasOpen) await repository.SaveAsync(notification, cancellationToken).ConfigureAwait(false);

            return taken;
        }, cancellationToken);
    }
}
