using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications.Contracts;

/// <summary>
/// Where a reply reaches the owner instance: from its own screen, and from the sync exchange that pulls
/// viewers' replies (<c>.devbook/architecture/06-runtime-view.md#notification-reply</c>). The owner checks it
/// against the question and accepts the first valid one, stores it, and hands it to the source's handler —
/// or keeps it for a handler that registers later. Rejected with <c>reply.invalid</c>, <c>reply.closed</c>,
/// <c>reply.owner_only</c>, <c>reply.wrong_instance</c> or <c>notification.already_answered</c>, and on a
/// viewer; the viewer can reply again.
/// </summary>
/// <remarks>Rule: .devbook/domain/notifications/requirements.md#requirement-the-first-valid-reply-wins</remarks>
public static class AcceptNotificationReply
{
    [OutsideUnitOfWork(NotificationWrites.CommitUnderTheGate)]
    public sealed record Command(NotificationReply Reply);
}
