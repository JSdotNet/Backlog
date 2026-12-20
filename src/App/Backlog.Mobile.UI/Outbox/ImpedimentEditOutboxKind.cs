using Backlog.Mobile.UI.Services;

namespace Backlog.Mobile.UI.Outbox;

/// <summary>
/// An impediment edit asked for on the phone, as an outbox entry: the <c>impediment-edit</c>
/// document <see cref="Goals.GoalsViewProjection"/> builds, pushed to
/// <c>POST /api/sync/tasks</c> beside the tasks (local ADR 0097 §7). The same wire as a task,
/// only the token differs; a retry sends the same document under the same id, so no
/// idempotency key is needed.
/// </summary>
public sealed class ImpedimentEditOutboxKind(CloudSyncClient sync) : IOutboxKind
{
    /// <summary>A stored value — the <c>kind</c> column of every queued impediment edit.</summary>
    public const string Token = "impediment-edit";

    public string Kind => Token;

    public Task<OutboxDelivery> SendAsync(OutboxEntry entry, CancellationToken cancellationToken)
    {
        var change = TaskOutboxKind.Read(entry);
        return OutboxDelivery.AttemptAsync(() => sync.PushTaskAsync(change, cancellationToken), cancellationToken);
    }
}
