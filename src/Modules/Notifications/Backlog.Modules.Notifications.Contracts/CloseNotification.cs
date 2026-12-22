using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications.Contracts;

/// <summary>
/// Closes an open notification for the publisher, or on the person's request, with an optional reason. A
/// reply that reaches the owner afterwards is rejected as closed. Refused for one already settled
/// (<c>notification.already_settled</c>), unknown (<c>notification.not_found</c>), and on a viewer.
/// </summary>
public static class CloseNotification
{
    [OutsideUnitOfWork(NotificationWrites.CommitUnderTheGate)]
    public sealed record Command(Guid NotificationId, string? Reason = null);
}
