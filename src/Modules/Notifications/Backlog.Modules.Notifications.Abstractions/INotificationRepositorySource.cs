namespace Backlog.Modules.Notifications.Abstractions;

/// <summary>
/// PORT — which repository each notification this owner pushes is about (local ADR 0039 §6),
/// composed by the desktop over its shell's resolution so the exchange never reaches into the
/// Sessions, Tasks or Devbook contexts. Optional: without one every notification reads "not known".
/// </summary>
/// <remarks>Rule: .devbook/domain/notifications/requirements.md#requirement-the-owner-publishes-the-repository-a-notification-is-about</remarks>
public interface INotificationRepositorySource
{
    /// <summary>
    /// The repository of each of <paramref name="notifications"/> that could be worked out, by
    /// id: its alias, or null for the Brain's. A notification left out of the answer is not
    /// known and is pushed with no repository. Called from the background exchange, never from
    /// a window's thread.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, string?>> ResolveAsync(
        IReadOnlyList<NotificationSnapshot> notifications,
        CancellationToken cancellationToken = default);
}
