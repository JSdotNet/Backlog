using global::Backlog.Modules.Notifications.Abstractions;

namespace Backlog.Modules.Notifications.UI;

/// <summary>
/// What the notification centre reads from its window that only the host can answer (local
/// ADR 0098 §2 and §5): the repository scope, which repository each notification is about, and
/// a repository's hue. One per window; a window whose host fills nothing lists every notification.
/// </summary>
/// <remarks>Rule: .devbook/domain/notifications/requirements.md#requirement-the-centre-follows-the-headers-repository-scope</remarks>
public sealed class NotificationsSurfaceWiring
{
    /// <summary>The repositories in the window's scope, by alias, the Brain as
    /// <c>BrainScope.Value</c>; empty for all.</summary>
    public Func<IReadOnlyList<string>>? RepositoryScope { get; set; }

    /// <summary>
    /// The repository each notification is about, by id: its alias, or null for one filed
    /// against no repository — the Brain's. A notification left out of the answer could not be
    /// worked out, and the centre shows it under every scope.
    /// </summary>
    public Func<IReadOnlyList<NotificationView>, CancellationToken, Task<IReadOnlyDictionary<Guid, string?>>>? RepositoriesOf { get; set; }

    /// <summary>Which identity hue a repository wears, by alias, or null.</summary>
    public Func<string?, int?>? RepositoryColour { get; set; }
}
