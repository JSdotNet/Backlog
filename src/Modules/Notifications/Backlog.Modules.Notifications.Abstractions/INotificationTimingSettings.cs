namespace Backlog.Modules.Notifications.Abstractions;

/// <summary>
/// The two timings the Notifications settings page edits for the question relay (local ADR
/// 0094 §8): how long without input makes the person away, and how long a question asked at the
/// keyboard waits before it is published. Machine-local; never travels.
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.md#presence</remarks>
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
