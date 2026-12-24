namespace Backlog.Modules.Notifications.Contracts;

/// <summary>
/// The notice the owner's screens and the operating system's notifications act on: raised once per
/// notification a command stored — published, answered, acknowledged, closed, marked delivered — from any
/// channel, after the command commits. A refused write stored nothing and raises nothing. Raised on the
/// thread that stored it; a screen marshals to its own. A listener that throws does not keep the change from
/// the others, and never fails the write.
/// </summary>
/// <remarks>Raised by the module alone, from the aggregate's own event (local ADR 0086 §6). One for the whole
/// host, so a listener in one scope hears a write made through another.</remarks>
public interface INotificationChangeNotice
{
    /// <summary>Raised after a notification was stored, with where it now stands and whether the command
    /// published it.</summary>
    event EventHandler<NotificationChanged>? Changed;
}
