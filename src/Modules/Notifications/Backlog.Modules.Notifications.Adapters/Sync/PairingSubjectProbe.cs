using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.Services;

namespace Backlog.Modules.Notifications.Adapters.Sync;

/// <summary>
/// The startup probe (<see cref="INotificationSubjectProbe"/>) for the Sync context's pairings:
/// a pairing has ended only when this process saw it end (<see cref="IPairings.HasEnded"/>), so
/// one from an earlier run stays live and its question waits for Allow or Refuse.
/// </summary>
/// <remarks>Term: .devbook/domain/notifications/domain.md#subject</remarks>
public sealed class PairingSubjectProbe(IPairings pairings) : INotificationSubjectProbe
{
    private readonly IPairings _pairings = pairings ?? throw new ArgumentNullException(nameof(pairings));

    public string Context => SyncNotificationSubjects.Context;

    public Task<bool> IsLiveAsync(NotificationSubject subject, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subject);

        // A type this context does not name is nothing it can say ended.
        if (subject.Type != SyncNotificationSubjects.Pairing) return Task.FromResult(true);

        return Task.FromResult(!Guid.TryParse(subject.Id, out var id) || !_pairings.HasEnded(id));
    }
}
