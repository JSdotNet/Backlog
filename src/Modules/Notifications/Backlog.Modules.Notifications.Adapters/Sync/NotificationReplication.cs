using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Notifications.Adapters.FileSystem;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.Notifications;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.SharedKernel;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Notifications.Adapters.Sync;

/// <summary>
/// The Notifications context's half of the notification exchange (local ADR 0039, local ADR
/// 0078): Sync's <see cref="INotificationReplication"/> answered over the owner's snapshots
/// (<see cref="INotificationSnapshots"/>) and its one reply gate (<see cref="INotificationReplies"/>).
/// What a notification is written as, which screenshots go with it and their bytes, the
/// repository it is about, whether a reply's owner may act on it, whether a reply is the answer
/// or an alert's acknowledgement, and closing one another desktop owns are decided here; the exchange keeps the transport, the
/// device check, the uploads and the tracking.
/// <para>
/// <see cref="INotifications"/> and <see cref="INotificationRepositorySource"/> are optional: a
/// head without the first closes nothing owned elsewhere (<see cref="OwnedElsewhereOutcome.NotKept"/>),
/// and one without the second pushes every notification as not known.
/// </para>
/// </summary>
public sealed class NotificationReplication : INotificationReplication
{
    /// <summary>
    /// A reply, an acknowledgement included, is accepted only from a device under the same owner
    /// as the notification (<c>.devbook/domain/notifications/domain.invariants.md#reply</c>, local
    /// ADR 0079). Asked of every reply before the owner's gate takes it, as the owner's second
    /// check after the service's partition (ADR 0039 §2); a refusal is answered with
    /// <c>reply.foreign_owner</c>, the code the phone and the extension already read.
    /// </summary>
    public static readonly Guard<(Guid ReplyOwner, Guid Owner)> ReplyComesFromTheSameOwner =
        Rule.Guard<(Guid ReplyOwner, Guid Owner)>(
            "notifications.reply.comes-from-the-same-owner",
            pair => pair.ReplyOwner == pair.Owner,
            "The reply comes from a device under another owner.");

    /// <summary>Why a notification the replica holds under another owner instance is closed
    /// here: the same id published on two desktops — a question both read from the same source —
    /// belongs to the desktop that put it on the replica first, and this one stays a viewer of it.</summary>
    public const string OwnedElsewhereReason = "Owned by another desktop";

    private readonly INotificationSnapshots _snapshots;
    private readonly INotificationReplies _replies;
    private readonly INotifications? _owner;
    private readonly INotificationRepositorySource? _repositories;

    public NotificationReplication(
        INotificationSnapshots snapshots,
        INotificationReplies replies,
        INotifications? owner = null,
        INotificationRepositorySource? repositories = null)
    {
        ArgumentNullException.ThrowIfNull(snapshots);
        ArgumentNullException.ThrowIfNull(replies);

        _snapshots = snapshots;
        _replies = replies;
        _owner = owner;
        _repositories = repositories;
    }

    public async Task<IReadOnlyList<OpenNotification>> ListOpenAsync(CancellationToken cancellationToken = default) =>
        [.. (await _snapshots.ListOpenAsync(cancellationToken).ConfigureAwait(false))
            .Select(snapshot => new OpenNotification(snapshot.Id, snapshot.Kind == NotificationKind.Question))];

    public async Task<OutgoingNotification?> GetAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
        await _snapshots.GetAsync(notificationId, cancellationToken).ConfigureAwait(false) is { } snapshot
            ? new SnapshotNotification(snapshot)
            : null;

    public async Task<IReadOnlyDictionary<Guid, PublishedRepository>> RepositoriesOfAsync(
        IReadOnlyList<Guid> notificationIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notificationIds);

        if (_repositories is null || notificationIds.Count == 0) return new Dictionary<Guid, PublishedRepository>();

        // Read again by id rather than taken back from the exchange: the repository is worked
        // out from the snapshot as it stands, and nothing here depends on which object the
        // exchange holds. One no longer held is left out, so it goes out as not known.
        var snapshots = new List<NotificationSnapshot>(notificationIds.Count);
        foreach (var id in notificationIds)
        {
            if (await _snapshots.GetAsync(id, cancellationToken).ConfigureAwait(false) is { } snapshot) snapshots.Add(snapshot);
        }

        if (snapshots.Count == 0) return new Dictionary<Guid, PublishedRepository>();

        var resolved = await _repositories.ResolveAsync(snapshots, cancellationToken).ConfigureAwait(false);

        return resolved.ToDictionary(entry => entry.Key, entry => NotificationPayloads.RepositoryOf(entry.Value));
    }

    public NotificationReplyResult CheckOwner(Guid replyOwnerId, Guid ownerId) =>
        ReplyComesFromTheSameOwner.Check((replyOwnerId, ownerId))
            ? NotificationReplyResult.Accepted
            : Refused(NotificationsErrors.ReplyForeignOwner());

    public NotificationReplyResult RefuseUnpairedDevice() => Refused(NotificationsErrors.ReplyUnpairedDevice());

    public async Task<NotificationReplyResult> AcceptReplyAsync(
        NotificationReplyPost reply,
        Guid fromDeviceId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reply);

        var taken = new NotificationReply(
            reply.Id,
            reply.NotificationId,
            reply.OwnerInstanceId,
            fromDeviceId,
            reply.ChoiceIds ?? [],
            reply.Text,
            reply.RepliedAt,
            reply.Note);

        // A reply to an alert is its acknowledgement (local ADR 0039 §2): the alert's kind is
        // what makes it one, and it never reaches the answer gate. One to a notification not held
        // here goes to the answer gate, which refuses it as not found.
        var held = await _snapshots.GetAsync(reply.NotificationId, cancellationToken).ConfigureAwait(false);
        if (held?.Kind == NotificationKind.Alert)
        {
            var acknowledged = await _replies.AcknowledgeAsync(taken, cancellationToken).ConfigureAwait(false);

            // A switch expression, so CS8509 proves both cases handled (app-defaults ADR 0005).
            return acknowledged switch
            {
                Ok => NotificationReplyResult.Accepted,
                Failure { Error: var refusal } => Refused(refusal),
            };
        }

        var outcome = await _replies.AcceptReplyAsync(taken, cancellationToken).ConfigureAwait(false);

        // A switch expression, so CS8509 proves both cases handled (app-defaults ADR 0005).
        return outcome switch
        {
            Ok<NotificationAnswer> => NotificationReplyResult.Accepted,
            Failure { Error: var refusal } => Refused(refusal),
        };
    }

    public async Task<OwnedElsewhereOutcome> CloseOwnedElsewhereAsync(Guid notificationId, CancellationToken cancellationToken = default)
    {
        if (_owner is null) return OwnedElsewhereOutcome.NotKept;

        var closed = await _owner.CloseAsync(notificationId, OwnedElsewhereReason, cancellationToken).ConfigureAwait(false);
        return closed is Failure ? OwnedElsewhereOutcome.NotClosed : OwnedElsewhereOutcome.Closed;
    }

    /// <summary>A refusal as the replica carries it to the phone and the extension: under the code
    /// the owner has always published (<see cref="NotificationsPublishedCodes"/>), never the id of
    /// the rule that made it.</summary>
    private static NotificationReplyResult Refused(Error error)
    {
        var code = NotificationsPublishedCodes.For(error);
        return NotificationReplyResult.Refused(new NotificationReplyRefusal(NotificationPayloads.ReasonFor(code), code, error.Message));
    }

    /// <summary>One snapshot, handed to the exchange: its wire form and its screenshots are
    /// written and read here.</summary>
    private sealed class SnapshotNotification(NotificationSnapshot snapshot) : OutgoingNotification(
        snapshot.Id,
        snapshot.State == NotificationState.Open,
        snapshot.CreatedAt,
        snapshot.SettledAt,
        snapshot.Answer?.ReplyId,
        [.. (snapshot.Images ?? []).Select(image => new NotificationScreenshot(image.Name, image.ContentType))])
    {
        private NotificationSnapshot Snapshot { get; } = snapshot;

        public override Task<ScreenshotRead> ReadScreenshotAsync(int index, CancellationToken cancellationToken = default) =>
            NotificationImageFiles.Read(Snapshot.Images![index], cancellationToken);

        public override NotificationChange ToChange(
            IReadOnlyList<NotificationReplyRejection> rejected,
            DateTimeOffset updatedAt,
            string? ownerName,
            PublishedRepository? repository,
            IReadOnlyList<AttachmentMetadata>? attachments) =>
            NotificationPayloads.ToChange(Snapshot, rejected, updatedAt, ownerName, repository, attachments);
    }
}
