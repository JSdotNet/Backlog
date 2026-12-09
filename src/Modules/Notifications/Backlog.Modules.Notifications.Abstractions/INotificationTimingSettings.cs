namespace Backlog.Modules.Notifications.Abstractions;

/// <summary>
/// The two timings the Notifications settings page shows and edits for the question
/// relay (local ADR 0041): how long without input makes the person away, and how long a
/// question asked at the keyboard waits before it is published.
/// <para>
/// The Sessions context owns what they mean (<c>.devbook/domain/sessions/domain.md#presence</c>);
/// this port is how the page reaches them without seeing that context
/// (<c>ModuleBoundaryTests</c>). A desktop host answers it over its workspace settings file,
/// which is machine-local: the timings never travel, like the presence they shape.
/// </para>
/// </summary>
public interface INotificationTimingSettings
{
    /// <summary>How long without keyboard or mouse input makes the person away.</summary>
    TimeSpan AwayAfter { get; }

    /// <summary>How long a question asked while the person is at the keyboard waits
    /// before it becomes a notification.</summary>
    TimeSpan NotifyAfter { get; }

    /// <summary>Keeps the two timings, answering why they could not be kept as one
    /// sentence, or null when they were.</summary>
    string? Set(TimeSpan awayAfter, TimeSpan notifyAfter);

    /// <summary>Raised after the timings change, wherever they were changed from.</summary>
    event Action? Changed;
}
