using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications.Sync;

/// <summary>
/// The Notifications context's answer to <see cref="IPairingNotices"/> (local ADR 0085 §11, Q2): the
/// pairing question and the not-refused alert published through <see cref="PublishNotification"/> as
/// <see cref="PairingQuestion"/> words them, and every notification about an ended pairing
/// closed with <see cref="SyncNotificationSubjects.EndedReason"/>. A head that composed no
/// notifications asks and closes nothing.
/// </summary>
public sealed class PairingNotices(PairingNoticeHandlers? notifications = null) : IPairingNotices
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

        var closed = await notifications.CloseForSubject.Handle(new CloseNotificationsForSubject.Command(PairingQuestion.Subject(pairingId), SyncNotificationSubjects.EndedReason), cancellationToken).ConfigureAwait(false);
        return closed switch { Failure { Error: var error } => new PairingNoticeResult(PairingNoticeOutcome.Refused, error.Message), _ => PairingNoticeResult.Done };
    }

    private async Task<PairingNoticeResult> PublishedAsync(NotificationDraft draft, CancellationToken cancellationToken)
    {
        if (notifications is null) return PairingNoticeResult.NotKept;

        var published = await notifications.Publish.Handle(new PublishNotification.Command(draft), cancellationToken).ConfigureAwait(false);
        return published switch { Failure { Error: var error } => new PairingNoticeResult(PairingNoticeOutcome.Refused, error.Message), _ => PairingNoticeResult.Done };
    }
}

/// <summary>The use cases <see cref="PairingNotices"/> sends: the publish of the pairing question and the close
/// of an ended pairing's notifications.</summary>
public sealed record PairingNoticeHandlers(
    ICommandHandler<PublishNotification.Command, Result<PublishNotification.Response>> Publish,
    ICommandHandler<CloseNotificationsForSubject.Command, Result<CloseNotificationsForSubject.Response>> CloseForSubject);
