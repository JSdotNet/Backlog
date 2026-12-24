using JSdotNet.Domain.Entities;

namespace Backlog.Modules.Notifications.Domain;

/// <summary>
/// The notification was stored changed: published, acknowledged, answered, closed or marked delivered —
/// whatever a screen shows of it may be stale. One per notification instance until its events are dequeued,
/// however many of its behaviours the command ran, and the publish's when the command published it. A
/// notification rebuilt from storage raises none, and a refused behaviour raises none.
/// </summary>
/// <param name="Notification">The notification that changed, as the command left it: the event step hands it
/// on once the command's handler has answered, so a listener reads it as it was stored, inside a unit of work
/// or not.</param>
/// <param name="Published">True when this command published it.</param>
/// <remarks>Decision: local ADR 0086 §6</remarks>
public sealed record NotificationUpdated(Notification Notification, bool Published) : IDomainEvent
{
    public Guid NotificationId => Notification.Id;
}
