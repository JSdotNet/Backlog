using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.SharedKernel;

namespace Backlog.Modules.Notifications.Adapters.Sync;

/// <summary>
/// The Notifications context's answer to <see cref="IPairingNotices"/> (local ADR 0078, Q2): the
/// pairing question and the not-refused alert published through <see cref="INotifications"/> as
/// <see cref="PairingQuestion"/> words them, and every notification about an ended pairing
/// closed with <see cref="SyncNotificationSubjects.EndedReason"/>. A head that composed no
/// notifications asks and closes nothing.
/// </summary>
public sealed class PairingNotices(INotifications? notifications = null) : IPairingNotices
{
    public Task<PairingNoticeResult> AskAsync(Guid pairingId, Guid deviceId, string deviceName, CancellationToken cancellationToken = default) =>
        PublishedAsync(PairingQuestion.Draft(pairingId, deviceId, deviceName), cancellationToken);

    public Task<PairingNoticeResult> NotRefusedAsync(
        Guid pairingId,
        Guid deviceId,
        string? deviceName,
        string code,
        string reason,
        CancellationToken cancellationToken = default) =>
        PublishedAsync(PairingQuestion.NotRefused(pairingId, deviceId, deviceName, code, reason), cancellationToken);

    public async Task<PairingNoticeResult> CloseAsync(Guid pairingId, CancellationToken cancellationToken = default)
    {
        if (notifications is null) return PairingNoticeResult.NotKept;

        var closed = await notifications.CloseForSubjectAsync(PairingQuestion.Subject(pairingId), SyncNotificationSubjects.EndedReason, cancellationToken).ConfigureAwait(false);
        return closed switch { Error error => new PairingNoticeResult(PairingNoticeOutcome.Refused, error.Message), Failure { Error: var error } => new PairingNoticeResult(PairingNoticeOutcome.Refused, error.Message), _ => PairingNoticeResult.Done };
    }

    private async Task<PairingNoticeResult> PublishedAsync(NotificationDraft draft, CancellationToken cancellationToken)
    {
        if (notifications is null) return PairingNoticeResult.NotKept;

        var published = await notifications.PublishAsync(draft, cancellationToken).ConfigureAwait(false);
        return published switch { Error error => new PairingNoticeResult(PairingNoticeOutcome.Refused, error.Message), Failure { Error: var error } => new PairingNoticeResult(PairingNoticeOutcome.Refused, error.Message), _ => PairingNoticeResult.Done };
    }
}
