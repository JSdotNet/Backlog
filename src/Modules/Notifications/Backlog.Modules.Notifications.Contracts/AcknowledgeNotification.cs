using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications.Contracts;

/// <summary>Acknowledges an open alert on this device. Refused for a question
/// (<c>notification.wrong_kind</c>), one already settled, and on a viewer.</summary>
public static class AcknowledgeNotification
{
    [OutsideUnitOfWork(NotificationWrites.CommitUnderTheGate)]
    public sealed record Command(Guid NotificationId);
}
