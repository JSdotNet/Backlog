using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;
using Backlog.Modules.Notifications.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications;

/// <summary>Publishes the draft as a notification this owner owns. A draft that names its id is published
/// under the gate, so two pulls racing to publish the same question store it once.</summary>
public sealed class PublishNotificationHandler(
    INotificationRepository repository,
    NotificationsInstance instance,
    NotificationWriteGate gate,
    TimeProvider time,
    IAppFeatureSettings? features = null) : ICommandHandler<PublishNotification.Command, Result<PublishNotification.Response>>
{
    public async Task<Result<PublishNotification.Response>> Handle(PublishNotification.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Draft);

        if (instance.IsViewer) return NotificationsInstance.ViewerOnly;
        if (features is not null && !features.IsEnabled(NotificationsFeatures.Notifications)) return NotificationsErrors.NotAvailable();

        var draft = command.Draft;
        if (draft.Id is not { } named) return await SaveNewAsync(Guid.NewGuid(), draft, cancellationToken).ConfigureAwait(false);

        if (named == Guid.Empty) return NotificationsErrors.IdRequired();

        // A named id is the source saying "this one thing": publishing it again - the next pull of the
        // same question - changes nothing, whatever state the first one reached.
        return await gate.RunAsync(
            async () => await repository.GetAsync(named, cancellationToken).ConfigureAwait(false) is not null
                ? new PublishNotification.Response(named)
                : await SaveNewAsync(named, draft, cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<PublishNotification.Response>> SaveNewAsync(Guid id, NotificationDraft draft, CancellationToken cancellationToken)
    {
        var published = Notification.Publish(id, instance.Me, draft, time.GetUtcNow());
        if (published is Failure { Error: var refused }) return refused;
        if (published is not Ok<Notification>(var notification)) throw new InvalidOperationException("A result is a success or a failure.");

        await repository.SaveAsync(notification, cancellationToken).ConfigureAwait(false);
        return new PublishNotification.Response(notification.Id);
    }
}
