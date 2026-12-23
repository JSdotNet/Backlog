using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain.Rules;
using Backlog.Modules.Notifications.FileSystem;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Contracts.DataTransferObjects.Notifications;
using Backlog.Modules.Sync.Contracts.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;


namespace Backlog.Modules.Notifications.Sync;

/// <summary>
/// The Notifications context's half of the notification exchange (local ADR 0039, local ADR
/// 0085 §11): Sync's <see cref="INotificationReplication"/> over the module's own use cases - the open
/// notifications and one notification as it stands to push, the one reply gate a reply and an
/// acknowledgement go through, and the close of one owned elsewhere - so every change it makes is
/// announced as any other write is. What is pushed and every decision on a reply are made here; the
/// exchange keeps the transport, device check, uploads and tracking. Without a close nothing owned
/// elsewhere is closed (<see cref="OwnedElsewhereOutcome.NotKept"/>); without
/// <see cref="INotificationRepositorySource"/> every notification goes out as not known.
/// </summary>
public sealed class NotificationReplication : INotificationReplication
{
    /// <summary>Why a notification the replica holds under another owner instance is closed
    /// here: the same id published on two desktops - a question both read from the same source -
    /// belongs to the desktop that put it on the replica first, and this one stays a viewer of it.</summary>
    public const string OwnedElsewhereReason = "Owned by another desktop";

    private readonly NotificationExchangeHandlers _handlers;
    private readonly INotificationRepositorySource? _repositories;

    public NotificationReplication(NotificationExchangeHandlers handlers, INotificationRepositorySource? repositories = null)
    {
        ArgumentNullException.ThrowIfNull(handlers);

        _handlers = handlers;
        _repositories = repositories;
    }

    public async Task<IReadOnlyList<OpenNotification>> ListOpenAsync(CancellationToken cancellationToken = default) =>
        [.. (await _handlers.ListOpen.Handle(new ListOpenNotifications.Query(), cancellationToken).ConfigureAwait(false))
            .Select(snapshot => new OpenNotification(snapshot.Id, snapshot.Kind == NotificationKind.Question))];

    public async Task<OutgoingNotification?> GetAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
        await _handlers.Get.Handle(new GetNotificationSnapshot.Query(notificationId), cancellationToken).ConfigureAwait(false) is { } snapshot
            ? new SnapshotNotification(snapshot)
            : null;

    public Task<IReadOnlyList<Guid>> ListSettledIdsSinceAsync(DateTimeOffset settledSince, CancellationToken cancellationToken = default) =>
        _handlers.ListSettled.Handle(new ListSettledNotificationIds.Query(settledSince), cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, PublishedRepository>> RepositoriesOfAsync(
        IReadOnlyList<Guid> notificationIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notificationIds);

        if (_repositories is null || notificationIds.Count == 0) return new Dictionary<Guid, PublishedRepository>();

        // Read again by id rather than taken back from the exchange: the repository is worked
        // out from the snapshot as it stands, and nothing here depends on which object the
        // exchange holds. One not held any more is left out, so it goes out as not known.
        var snapshots = new List<NotificationSnapshot>(notificationIds.Count);
        foreach (var id in notificationIds)
        {
            if (await _handlers.Get.Handle(new GetNotificationSnapshot.Query(id), cancellationToken).ConfigureAwait(false) is { } snapshot) snapshots.Add(snapshot);
        }

        if (snapshots.Count == 0) return new Dictionary<Guid, PublishedRepository>();

        var resolved = await _repositories.ResolveAsync(snapshots, cancellationToken).ConfigureAwait(false);

        return resolved.ToDictionary(entry => entry.Key, entry => NotificationPayloads.RepositoryOf(entry.Value));
    }

    public NotificationReplyResult CheckOwner(Guid replyOwnerId, Guid ownerId) =>
        ReplicationRules.ReplyComesFromTheSameOwner.Check((replyOwnerId, ownerId))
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
        var held = await _handlers.Get.Handle(new GetNotificationSnapshot.Query(reply.NotificationId), cancellationToken).ConfigureAwait(false);
        if (held?.Kind == NotificationKind.Alert)
        {
            var acknowledged = await _handlers.Acknowledge.Handle(new AcknowledgeNotificationReply.Command(taken), cancellationToken).ConfigureAwait(false);

            // A switch expression, so CS8509 proves both cases handled (app-defaults ADR 0007).
            return acknowledged switch
            {
                Ok => NotificationReplyResult.Accepted,
                Failure { Error: var refusal } => Refused(refusal),
            };
        }

        var outcome = await _handlers.Accept.Handle(new AcceptNotificationReply.Command(taken), cancellationToken).ConfigureAwait(false);

        // A switch expression, so CS8509 proves both cases handled (app-defaults ADR 0007).
        return outcome switch
        {
            Ok<NotificationAnswer> => NotificationReplyResult.Accepted,
            Failure { Error: var refusal } => Refused(refusal),
        };
    }

    public async Task<OwnedElsewhereOutcome> CloseOwnedElsewhereAsync(Guid notificationId, CancellationToken cancellationToken = default)
    {
        if (_handlers.Close is not { } close) return OwnedElsewhereOutcome.NotKept;

        var closed = await close.Handle(new CloseNotification.Command(notificationId, OwnedElsewhereReason), cancellationToken).ConfigureAwait(false);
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

/// <summary>The use cases <see cref="NotificationReplication"/> sends, in one parameter: the open
/// notifications and one as it stands, the ids of those settled since a time, a reply and an acknowledgement through the one gate, and the close of
/// one owned elsewhere, or null where the head composed none.</summary>
public sealed record NotificationExchangeHandlers(
    IQueryHandler<ListOpenNotifications.Query, IReadOnlyList<NotificationSnapshot>> ListOpen,
    IQueryHandler<GetNotificationSnapshot.Query, NotificationSnapshot?> Get,
    IQueryHandler<ListSettledNotificationIds.Query, IReadOnlyList<Guid>> ListSettled,
    ICommandHandler<AcceptNotificationReply.Command, Result<NotificationAnswer>> Accept,
    ICommandHandler<AcknowledgeNotificationReply.Command, Result> Acknowledge,
    ICommandHandler<CloseNotification.Command, Result>? Close = null);
