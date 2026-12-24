using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications.Contracts;

/// <summary>
/// Takes a viewer's acknowledgement of an alert — a reply with no choice, no text and no note (local ADR
/// 0039 §2): the first moves the open alert to Acknowledged and records the device it came from, and one
/// that reaches an alert already acknowledged changes nothing. Rejected with <c>reply.closed</c> for an alert
/// that closed first, <c>reply.invalid</c> for one that carries anything, <c>reply.wrong_instance</c>, or
/// <c>notification.wrong_kind</c> for a question.
/// </summary>
public static class AcknowledgeNotificationReply
{
    [OutsideUnitOfWork(NotificationWrites.CommitUnderTheGate)]
    public sealed record Command(NotificationReply Acknowledgement);
}
