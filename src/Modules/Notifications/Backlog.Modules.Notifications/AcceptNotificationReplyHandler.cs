using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;
using Backlog.Modules.Notifications.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications;

/// <summary>Accepts the reply under the gate and stores the answer, then hands it to the source's handler.
/// The answer is stored before <see cref="AnswerDelivery"/> hands it on.</summary>
/// <remarks>Rule: .devbook/domain/notifications/requirements.md#requirement-the-first-valid-reply-wins</remarks>
public sealed class AcceptNotificationReplyHandler(
    INotificationRepository repository,
    NotificationsInstance instance,
    NotificationWriteGate gate,
    AnswerDelivery delivery,
    TimeProvider time) : ICommandHandler<AcceptNotificationReply.Command, Result<NotificationAnswer>>
{
    public async Task<Result<NotificationAnswer>> Handle(AcceptNotificationReply.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var reply = command.Reply ?? throw new ArgumentException("A reply is required.", nameof(command));

        if (instance.IsViewer) return NotificationsInstance.ViewerOnly;

        var accepted = await gate.RunAsync(async () =>
        {
            var notification = await repository.GetAsync(reply.NotificationId, cancellationToken).ConfigureAwait(false);
            if (notification is null) return Result.Failure<NotificationAnswer>(NotificationsErrors.NotFound(reply.NotificationId));

            var taken = notification.Accept(reply, instance.Me, time.GetUtcNow());
            if (taken is Ok<NotificationAnswer>) await repository.SaveAsync(notification, cancellationToken).ConfigureAwait(false);

            return taken;
        }, cancellationToken).ConfigureAwait(false);

        if (accepted is not Ok<NotificationAnswer>) return accepted;

        // The answer is stored and settled: a delivery that fails past the handler - the store refusing
        // the delivered mark - leaves it waiting for the next start's replay, and the reply is still the
        // accepted one.
        try
        {
            await delivery.DeliverAsync(reply.NotificationId, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Nothing to undo; the replay hands it over.
        }

        return accepted;
    }
}
