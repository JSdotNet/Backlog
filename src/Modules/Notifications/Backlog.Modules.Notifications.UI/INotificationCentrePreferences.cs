namespace Backlog.Modules.Notifications.UI;

/// <summary>
/// How this machine last had the notification centre drawn: its Group by, its filters and
/// whether it lists settled notifications. Kept per device, never synced; a host that composes
/// none holds the choices for the life of the pane.
/// </summary>
/// <remarks>Rule: .devbook/domain/notifications/requirements.md#requirement-the-centre-remembers-its-choices-and-clear-filters-resets-only-the-filters</remarks>
public interface INotificationCentrePreferences
{
    /// <summary>The choices last made on this device; every part null until made.</summary>
    NotificationCentreChoices Choices { get; }

    /// <summary>Remembers <paramref name="choices"/> on this device.</summary>
    void Remember(NotificationCentreChoices choices);
}

/// <summary>
/// The centre's choices, each by the option's own slug, null for the default: Group by
/// (<c>repository</c>, <c>system</c>, <c>asked-by</c>, <c>subject</c>, <c>none</c>; null follows
/// the scope), Asked by (<c>ai-agent</c>, <c>person</c>), Kind (<c>questions</c>,
/// <c>alerts</c>) and From (a system's name); an unknown slug reads as the default.
/// <see cref="ShowSettled"/> <c>true</c> lists the settled beside the open ones; null hides them.
/// </summary>
public sealed record NotificationCentreChoices(
    string? GroupBy = null,
    string? AskedBy = null,
    string? Kind = null,
    string? From = null,
    bool? ShowSettled = null);
