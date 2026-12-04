using System.Security.Cryptography;

using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Mcp;

using JSdotNet.Domain.Rules;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Sync.Adapters.Notifications;

/// <summary>What one exchange did, for a screen to show and a test to assert.</summary>
/// <param name="Pushed">Notifications the replica took.</param>
/// <param name="Accepted">Replies accepted as an answer.</param>
/// <param name="Rejected">Replies rejected with a reason.</param>
/// <param name="PolledReplies">Whether the replies were listed at all — only while a question
/// is open.</param>
/// <param name="At">When the exchange finished.</param>
public sealed record NotificationSyncSummary(int Pushed, int Accepted, int Rejected, bool PolledReplies, DateTimeOffset At);

/// <summary>
/// One exchange of the owner instance with the notification replica (local ADR 0039,
/// <c>.devbook/arc42/06-runtime-view.md#notification-reply</c>):
/// <list type="number">
/// <item>push the notifications published here, and the ones that settled here, since the last
/// push;</item>
/// <item>while any question is open, list the replies addressed to this instance and hand each,
/// in the order the replica took them, to <see cref="INotificationReplies.AcceptReplyAsync"/> —
/// the owner's one gate, so the first valid reply wins and every later one is rejected with its
/// reason;</item>
/// <item>delete each reply once processed, and push the notifications the replies settled or
/// added a rejection to.</item>
/// </list>
/// <para>
/// The owner checks the account again before it accepts: a reply the replica stamped with
/// another owner is rejected as <c>reply.foreign_owner</c> — the service's partition already
/// keeps one out, and this is the second check ADR 0039 §2 asks for.
/// </para>
/// <para>
/// It checks the device too: a reply to an open notification from a device that is not one of
/// the owner's paired devices now — revoked, or never one of them — is rejected as
/// <c>reply.unpaired_device</c> before the gate takes it, for every source, and audited as a
/// dropped answer (ADR 0058, Phase 2). The notification stays open, so a paired device can
/// still answer it. A device that cannot be checked stops the exchange before that reply is
/// deleted, and the next cycle reads it again.
/// </para>
/// <para>
/// Processing is idempotent, so a reply whose delete failed is safe to see again: one that is
/// already the answer, or already rejected, is only deleted.
/// </para>
/// <para>
/// A notification that opens with screenshots (ADR 0039 §7) is pushed only once each of them is
/// on the attachment store: here, in the exchange and never in the call that published it, each
/// file is read, hashed and uploaded under the id <see cref="NotificationAttachments.IdFor"/>
/// derives, then the push names them. A failure that may pass holds the notification for the next
/// cycle; an image the store refuses, or that is gone from disk, is left out and the notification
/// still goes. So is a file another program holds open, which holds the notification too — until
/// <see cref="BusyScreenshotWait"/> after the question was asked, when it goes without that image.
/// </para>
/// </summary>
public sealed partial class NotificationSyncSession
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

    /// <summary>
    /// A reply to an open notification is accepted only from a device that is one of the owner's
    /// paired devices now (<c>.devbook/domain/notifications/domain.invariants.md#reply</c>, ADR
    /// 0058 Phase 2, local ADR 0079). Asked of the sender's standing before the owner's gate
    /// takes the reply; a refusal is answered with <c>reply.unpaired_device</c>, the code the
    /// phone and the extension already read, and audited as a dropped answer.
    /// </summary>
    public static readonly Guard<DeviceStanding> ReplyComesFromADevicePairedNow =
        Rule.Guard<DeviceStanding>(
            "notifications.reply.comes-from-a-device-paired-now",
            standing => standing == DeviceStanding.Paired,
            standing => $"The reply comes from a device that is not paired now ({standing}).");

    /// <summary>How many notifications go in one push — half the service's cap, since one
    /// may weigh 64 KB.</summary>
    internal const int PushBatchSize = 50;

    /// <summary>How long a settled notification is remembered after its last push — the
    /// replica's own retention, after which it is gone there too.</summary>
    internal static readonly TimeSpan SettledRetention = TimeSpan.FromDays(30);

    /// <summary>How often an open notification is pushed again although nothing changed, so
    /// its replica copy's backstop expiry (90 days) never catches up with a question still
    /// waiting on a running desktop.</summary>
    internal static readonly TimeSpan OpenRefresh = TimeSpan.FromDays(7);

    /// <summary>How often an open question is pushed again although nothing changed, so a
    /// viewer reading its stamp can tell a desktop that is running from one that is asleep
    /// (<c>.devbook/domain/notifications/features.md#answering-from-another-device</c>): the
    /// phone says "delivers on wake" once the owner's newest stamp is older than
    /// <see cref="PresenceWindow"/>.</summary>
    public static readonly TimeSpan PresenceRefresh = TimeSpan.FromMinutes(10);

    /// <summary>How old the newest stamp of an owner's open questions may be before a viewer
    /// reads the owner as offline: one <see cref="PresenceRefresh"/>, a cycle of the worker
    /// that pushes it, and a margin for a slow pull.</summary>
    public static readonly TimeSpan PresenceWindow = TimeSpan.FromMinutes(15);

    /// <summary>How long after a notification was published a screenshot another program holds
    /// open keeps it from being pushed. Past this the notification goes without that image, so
    /// one locked file never keeps a question from the phone.</summary>
    internal static readonly TimeSpan BusyScreenshotWait = TimeSpan.FromMinutes(10);

    /// <summary>The most rejections one notification carries. More is a viewer replying in a
    /// loop; the oldest drop off.</summary>
    internal const int MaxRejectionsPerNotification = 20;

    private readonly NotificationSyncClient _client;
    private readonly INotificationReplication _notifications;
    private readonly INotificationReplies _replies;
    private readonly INotificationSyncStateStore _state;
    private readonly IDeviceCredentialStore _credentials;
    private readonly IDeviceIdentitySource _identity;
    private readonly TimeProvider _time;
    private readonly INotifications? _owner;
    private readonly INotificationRepositorySource? _repositories;
    private readonly IPairedDevices? _devices;
    private readonly IMcpAuditLog? _audit;
    private readonly ILogger _log;

    /// <summary>The paired devices a reply's sender is checked against, so a composition test
    /// can see the host handed this session its own.</summary>
    internal IPairedDevices? PairedDevices => _devices;

    /// <summary>Where a dropped answer is recorded, for the same composition test.</summary>
    internal IMcpAuditLog? AuditLog => _audit;

    /// <summary>Why a notification the replica holds under another owner instance is closed
    /// here: the same id published on two desktops — a question both read from the same source —
    /// belongs to the desktop that put it on the replica first, and this one stays a viewer of it.</summary>
    public const string OwnedElsewhereReason = "Owned by another desktop";

    public NotificationSyncSession(
        NotificationSyncClient client,
        INotificationReplication notifications,
        INotificationReplies replies,
        INotificationSyncStateStore state,
        IDeviceCredentialStore credentials,
        IDeviceIdentitySource identity,
        TimeProvider time,
        ILogger<NotificationSyncSession>? log = null,
        INotifications? owner = null,
        INotificationRepositorySource? repositories = null,
        IPairedDevices? devices = null,
        IMcpAuditLog? audit = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(notifications);
        ArgumentNullException.ThrowIfNull(replies);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(time);

        _client = client;
        _notifications = notifications;
        _replies = replies;
        _state = state;
        _credentials = credentials;
        _identity = identity;
        _time = time;
        _owner = owner;
        _repositories = repositories;
        _devices = devices;
        _audit = audit;
        _log = log ?? NullLogger<NotificationSyncSession>.Instance;
    }

    /// <summary>Push, then — only while a question is open — process the replies and push what
    /// they changed. Nothing open and nothing new means no request at all.</summary>
    public Task<Result<NotificationSyncSummary>> SyncAsync(CancellationToken cancellationToken = default) =>
        SyncAsync(pollReplies: true, cancellationToken);

    /// <summary>
    /// The same exchange, with the reply listing left to the caller. <paramref name="pollReplies"/>
    /// false is the scheduled tick while the desktop's nudge socket is open (local ADR 0039 §4):
    /// a reply then announces itself, so the tick only pushes, and the sync service is not woken
    /// every two minutes to say there is nothing. The cycle that settles a question still lists
    /// the replies once, whatever this says.
    /// </summary>
    public async Task<Result<NotificationSyncSummary>> SyncAsync(bool pollReplies, CancellationToken cancellationToken = default)
    {
        if (_credentials.Current is not { } me)
        {
            return Result.Failure<NotificationSyncSummary>(Error.Conflict(
                "sync.not_paired", "This device is not paired, so it has no notifications to carry."));
        }

        ReconcileIdentity(me);

        var open = await _notifications.ListOpenAsync(cancellationToken).ConfigureAwait(false);
        MarkLocalChanges(open);

        var pushed = await PushDirtyAsync(cancellationToken).ConfigureAwait(false);
        return pushed switch
        {
            Ok<(int Pushed, bool Settled)>(var pushCounts) => await RepliedAsync(pushCounts).ConfigureAwait(false),
            Error error => error,
        };

        async Task<Result<NotificationSyncSummary>> RepliedAsync((int Pushed, bool Settled) pushCounts)
        {
            // Replies are listed while a question is open, and once more in the cycle that pushes a
            // notification as settled: a reply that reached the service before the question closed
            // here is then rejected as closed rather than left waiting for the backstop expiry.
            if ((!pollReplies || !open.Any(notification => notification.Kind == NotificationKind.Question)) && !pushCounts.Settled)
            {
                Prune();
                return Result.Success(new NotificationSyncSummary(pushCounts.Pushed, 0, 0, PolledReplies: false, _time.GetUtcNow()));
            }

            var processed = await ProcessRepliesAsync(me, cancellationToken).ConfigureAwait(false);
            return processed switch
            {
                Ok<(int Accepted, int Rejected)>(var replyCounts) => await PushedAfterAsync(replyCounts).ConfigureAwait(false),
                Error error => error,
            };

            async Task<Result<NotificationSyncSummary>> PushedAfterAsync((int Accepted, int Rejected) replyCounts)
            {
                var pushedAfter = await PushDirtyAsync(cancellationToken).ConfigureAwait(false);
                return pushedAfter switch
                {
                    Ok<(int Pushed, bool Settled)>(var laterPushCounts) => Summed(laterPushCounts),
                    Error error => error,
                };

                Result<NotificationSyncSummary> Summed((int Pushed, bool Settled) laterPushCounts)
                {
                    Prune();

                    return Result.Success(new NotificationSyncSummary(
                        pushCounts.Pushed + laterPushCounts.Pushed,
                        replyCounts.Accepted,
                        replyCounts.Rejected,
                        PolledReplies: true,
                        _time.GetUtcNow()));
                }
            }
        }
    }

    /// <summary>Follows a new pairing. Under the same owner the instance keeps its progress and
    /// pushes everything it tracks again under the new device; under another owner it starts
    /// over, since nothing it pushed is that owner's.</summary>
    private void ReconcileIdentity(DeviceCredential me)
    {
        var state = _state.Current;
        if (state.OwnerId == me.OwnerId && state.DeviceId == me.DeviceId) return;

        if (state.OwnerId == me.OwnerId)
        {
            // Paired again under the same owner: the notifications are still this
            // instance's, so keep what was decided about their replies and push every one
            // again under the new device, which then speaks for the instance.
            _state.Save(state with
            {
                DeviceId = me.DeviceId,
                Tracked = state.Tracked.ToDictionary(entry => entry.Key, entry => entry.Value with { Dirty = true }),
            });
            return;
        }

        _state.Save(NotificationSyncState.Nowhere with { OwnerId = me.OwnerId, DeviceId = me.DeviceId });
    }

    /// <summary>A notification open here that was never pushed is new; one pushed open that is
    /// no longer open settled here; one pushed open a week ago is due to refresh its replica
    /// copy's expiry; an open question pushed more than <see cref="PresenceRefresh"/> ago is
    /// due to say this desktop is still running. All four go on the next push.</summary>
    private void MarkLocalChanges(IReadOnlyList<NotificationSnapshot> open)
    {
        var tracked = new Dictionary<Guid, TrackedNotification>(_state.Current.Tracked);
        var openIds = open.Select(notification => notification.Id).ToHashSet();
        var questionIds = open.Where(notification => notification.Kind == NotificationKind.Question).Select(notification => notification.Id).ToHashSet();
        var changed = false;

        foreach (var id in openIds.Where(id => !tracked.ContainsKey(id)))
        {
            tracked[id] = new TrackedNotification(PushedState: null, Dirty: true, RejectedReplies: []);
            changed = true;
        }

        var refreshBefore = _time.GetUtcNow() - OpenRefresh;
        var presenceBefore = _time.GetUtcNow() - PresenceRefresh;

        foreach (var (id, entry) in tracked.ToList())
        {
            if (entry.Dirty || entry.PushedState != NotificationStates.Open) continue;

            if (!openIds.Contains(id)
                || entry.PushedAt is not { } pushedAt
                || pushedAt < refreshBefore
                || (questionIds.Contains(id) && !entry.Withheld && pushedAt < presenceBefore))
            {
                tracked[id] = entry with { Dirty = true };
                changed = true;
            }
        }

        if (changed) _state.Save(_state.Current with { Tracked = tracked });
    }

    /// <summary>Pushes every dirty notification as it stands now, in batches, and marks each
    /// batch pushed once the replica took it. One the service would refuse is left out and
    /// named in a warning rather than sent to have its batch refused whole; one the replica holds
    /// under another owner instance is named in a warning and not offered again. Answers how many
    /// the replica took, and whether any of them went out settled.</summary>
    private async Task<Result<(int Pushed, bool Settled)>> PushDirtyAsync(CancellationToken cancellationToken)
    {
        var dirty = _state.Current.Tracked.Where(entry => entry.Value.Dirty).Select(entry => entry.Key).ToList();
        var pushed = 0;
        var settled = false;

        for (var start = 0; start < dirty.Count; start += PushBatchSize)
        {
            var batch = new List<(NotificationChange Change, NotificationSnapshot Snapshot)>();
            var held = new List<NotificationSnapshot>();

            foreach (var id in dirty.Skip(start).Take(PushBatchSize))
            {
                var snapshot = await _notifications.GetAsync(id, cancellationToken).ConfigureAwait(false);

                if (snapshot is null)
                {
                    Forget(id);
                    continue;
                }

                held.Add(snapshot);
            }

            var repositories = await RepositoriesOfAsync(held, cancellationToken).ConfigureAwait(false);

            foreach (var snapshot in held)
            {
                var id = snapshot.Id;
                var repository = repositories.TryGetValue(id, out var alias) ? PublishedRepository.Of(alias) : null;

                var (waiting, attachments) = await AttachmentsOfAsync(snapshot, cancellationToken).ConfigureAwait(false);

                // Held for the next cycle, still dirty: an upload failed in a way that may pass.
                if (waiting) continue;

                var entry = _state.Current.Tracked[id];
                var change = NotificationPayloads.ToChange(snapshot, entry.RejectedReplies, StampAfter(entry.PushedAt), _credentials.Current?.DeviceName, repository, attachments);

                if (NotificationRecordLimits.WhyRefused(change) is { } reason)
                {
                    // Never the body or the title: only the id and the rule.
                    LogNotificationLeftOutOfPush(_log, id, reason);

                    Update(id, entry with { Dirty = false, PushedState = change.State, SettledAt = snapshot.SettledAt, PushedAt = change.UpdatedAt, Withheld = true });
                    continue;
                }

                batch.Add((change, snapshot));
            }

            if (batch.Count == 0) continue;

            var response = await _client.PushAsync([.. batch.Select(item => item.Change)], cancellationToken).ConfigureAwait(false);
            Error? failure = response switch
            {
                Ok<PushNotificationsResponse>(var answer) => await SentAsync(answer).ConfigureAwait(false),
                Error error => error,
            };
            if (failure is { } failed) return failed;

            // Null once the batch is counted, marked and its foreign ids closed, so the loop goes on.
            async Task<Error?> SentAsync(PushNotificationsResponse answer)
            {
                pushed += answer.Accepted;

                var notOwned = (answer.NotOwned ?? []).ToHashSet();
                var attachmentsMissing = (answer.AttachmentsMissing ?? []).ToHashSet();

                foreach (var id in notOwned)
                {
                    // An id the replica holds under another owner instance: a collision nothing
                    // here can mend, so it is named once and not offered on every cycle.
                    LogNotificationNotOwned(_log, id);
                }

                foreach (var (change, snapshot) in batch)
                {
                    if (attachmentsMissing.Contains(change.Id))
                    {
                        // The store no longer holds an image the push named — its lifecycle rule took
                        // it, or a restart lost it. Not written: the next cycle uploads again, under
                        // the same ids, and pushes it then.
                        LogNotificationAttachmentsMissing(_log, change.Id);
                        Update(change.Id, _state.Current.Tracked[change.Id] with { Dirty = true, Attachments = null });
                        continue;
                    }

                    settled |= change.State != NotificationStates.Open;

                    Update(change.Id, _state.Current.Tracked[change.Id] with
                    {
                        Dirty = false,
                        PushedState = change.State,
                        SettledAt = snapshot.SettledAt,
                        PushedAt = change.UpdatedAt,
                        Withheld = notOwned.Contains(change.Id),
                    });
                }

                await CloseOwnedElsewhereAsync(notOwned, cancellationToken).ConfigureAwait(false);
                return null;
            }
        }

        return (pushed, settled);
    }

    /// <summary>
    /// The screenshots <paramref name="snapshot"/> names, as they are on the attachment store —
    /// uploaded now when this entry has not recorded them yet — or none when it names none.
    /// <c>Waiting</c> when an upload failed in a way that may pass: the notification then waits
    /// for the next cycle rather than going without an image the person would have seen. An image
    /// gone from disk, past its bound, or refused by the store is left out, by its place in the
    /// list and never its path. One another program holds open waits like a failed upload, until
    /// <see cref="BusyScreenshotWait"/> after <see cref="NotificationSnapshot.CreatedAt"/>; then it
    /// is left out too.
    /// </summary>
    private async Task<(bool Waiting, IReadOnlyList<AttachmentMetadata>? Attachments)> AttachmentsOfAsync(
        NotificationSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        if (snapshot.Images is not { Count: > 0 } images) return (false, null);

        var entry = _state.Current.Tracked[snapshot.Id];
        if (entry.Attachments is { } known) return (false, known);

        var named = new List<AttachmentMetadata>(images.Count);

        for (var index = 0; index < images.Count; index++)
        {
            var image = images[index];
            var read = await NotificationImageFiles.Read(image, cancellationToken).ConfigureAwait(false);

            if (read.Busy)
            {
                if (_time.GetUtcNow() - snapshot.CreatedAt < BusyScreenshotWait)
                {
                    LogScreenshotBusy(_log, snapshot.Id, index);
                    return (true, null);
                }

                LogScreenshotBusyLeftOut(_log, snapshot.Id, index);
                continue;
            }

            if (read.Bytes is not { } bytes)
            {
                LogScreenshotUnreadable(_log, snapshot.Id, index);
                continue;
            }

            var sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
            var attachment = new AttachmentMetadata(
                NotificationAttachments.IdFor(snapshot.Id, sha256),
                image.Name.Trim(),
                image.ContentType.Trim().ToLowerInvariant(),
                bytes.Length,
                sha256);

            var uploaded = await _client.PutAttachmentAsync(attachment, bytes, cancellationToken).ConfigureAwait(false);

            // A switch expression, so CS8509 proves both cases handled (app-defaults ADR 0005).
            var waiting = uploaded switch
            {
                Ok<StoredAttachment> => Named(),
                Error refusal => Refused(refusal),
            };

            if (waiting) return (true, null);

            bool Named()
            {
                named.Add(attachment);
                return false;
            }

            bool Refused(Error refusal)
            {
                if (IsRefusal(refusal))
                {
                    LogScreenshotRefused(_log, snapshot.Id, index, refusal.Code);
                    return false;
                }

                LogScreenshotUploadFailed(_log, snapshot.Id, index, refusal.Code);
                return true;
            }
        }

        // Two screenshots with the same bytes derive the same id: one attachment, named once,
        // or the service refuses the notification for naming it twice.
        IReadOnlyList<AttachmentMetadata> once = [.. named.DistinctBy(attachment => attachment.Id)];

        Update(snapshot.Id, entry with { Attachments = once });
        return (false, once);
    }


    /// <summary>Whether the store refused the upload for good — too large, a type it does not
    /// keep, different bytes under the id, a malformed upload — so a retry would be refused too.</summary>
    private static bool IsRefusal(Error error) => error.Code is
        SyncErrorCodes.AttachmentTooLarge
        or SyncErrorCodes.AttachmentTypeNotAllowed
        or SyncErrorCodes.AttachmentConflict
        or SyncErrorCodes.AttachmentInvalid
        or "sync.http_409"
        or "sync.http_413"
        or "sync.http_415";

    /// <summary>The repository each of <paramref name="notifications"/> is about, as it stands
    /// now (local ADR 0039 §6), or nothing at all without a source. A source that fails is a
    /// convenience lost, never a push lost: its notifications go out as not known.</summary>
    private async Task<IReadOnlyDictionary<Guid, string?>> RepositoriesOfAsync(
        IReadOnlyList<NotificationSnapshot> notifications,
        CancellationToken cancellationToken)
    {
        if (_repositories is null || notifications.Count == 0) return new Dictionary<Guid, string?>();

        try
        {
            return await _repositories.ResolveAsync(notifications, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogRepositoriesUnresolved(_log, exception, notifications.Count);
            return new Dictionary<Guid, string?>();
        }
    }

    /// <summary>
    /// Closes the local copy of each open notification the replica holds under another owner
    /// instance, and marks it pushed as closed so it is not offered again. A source that names its
    /// notifications by a derived id — one spec-manager question read on two signed-in desktops —
    /// publishes the same id on both, and the replica's one-writer rule keeps the first; the second
    /// desktop then stops asking the person, rather than taking an answer the owner never sees.
    /// </summary>
    private async Task CloseOwnedElsewhereAsync(IReadOnlySet<Guid> notOwned, CancellationToken cancellationToken)
    {
        if (_owner is null) return;

        foreach (var id in notOwned)
        {
            var closed = await _owner.CloseAsync(id, OwnedElsewhereReason, cancellationToken).ConfigureAwait(false);
            if (closed is Error) continue;

            if (_state.Current.Tracked.TryGetValue(id, out var entry))
            {
                Update(id, entry with { Dirty = false, PushedState = NotificationStates.Closed, SettledAt = _time.GetUtcNow() });
            }
        }
    }

    /// <summary>Now, or just after <paramref name="previous"/> when the clock reads earlier:
    /// the replica drops a change older than the one it holds, so a stamp never goes back.</summary>
    private DateTimeOffset StampAfter(DateTimeOffset? previous)
    {
        var now = _time.GetUtcNow();

        return previous is { } last && now <= last ? last.AddMilliseconds(1) : now;
    }

    /// <summary>Processes the replies addressed to this instance, oldest first, and deletes
    /// each once processed.</summary>
    private async Task<Result<(int Accepted, int Rejected)>> ProcessRepliesAsync(DeviceCredential me, CancellationToken cancellationToken)
    {
        var listed = await _client.ListRepliesAsync(_identity.Current.Id, NotificationSyncClient.DefaultMaxReplies, cancellationToken).ConfigureAwait(false);
        return listed switch
        {
            Ok<PullNotificationRepliesResponse>(var replyPage) => await ProcessedAsync(replyPage).ConfigureAwait(false),
            Error error => error,
        };

        async Task<Result<(int Accepted, int Rejected)>> ProcessedAsync(PullNotificationRepliesResponse replyPage)
        {
            _state.Save(_state.Current with { LastReplyPoll = _time.GetUtcNow() });

            var accepted = 0;
            var rejected = 0;

            // Each device's standing is read once a cycle, however many of its replies it takes.
            var standings = new Dictionary<Guid, DeviceStanding>();

            // The order the service took them in; its stamp is in seconds, so two replies in the
            // same second are put in the order the people made them.
            foreach (var record in replyPage.Replies.OrderBy(record => record.ServerTimestamp).ThenBy(record => record.Reply.RepliedAt))
            {
                var reply = record.Reply;
                var snapshot = await _notifications.GetAsync(reply.NotificationId, cancellationToken).ConfigureAwait(false);

                if (!AlreadyProcessed(record, snapshot))
                {
                    Result<NotificationAnswer> outcome;

                    if (!ReplyComesFromTheSameOwner.Check((record.OwnerId, me.OwnerId)))
                    {
                        outcome = Result.Failure<NotificationAnswer>(NotificationsErrors.ReplyForeignOwner());
                    }
                    else
                    {
                        var paired = await FromPairedDeviceAsync(record, snapshot, me, standings, cancellationToken).ConfigureAwait(false);

                        // Stop here, before the delete: the reply is listed again next cycle.
                        if (paired is Error unread) return Result.Failure<(int, int)>(unread);

                        outcome = paired is Ok<bool> { Value: true }
                            ? await _replies.AcceptReplyAsync(ToReply(record, me), cancellationToken).ConfigureAwait(false)
                            : Result.Failure<NotificationAnswer>(NotificationsErrors.ReplyUnpairedDevice());
                    }

                    // A switch expression, so CS8509 proves both cases handled (app-defaults ADR 0005).
                    var taken = outcome switch
                    {
                        Ok<NotificationAnswer> => Accept(),
                        Error refusal => Refuse(refusal),
                    };

                    if (taken) accepted++;
                    else rejected++;

                    bool Accept()
                    {
                        MarkDirty(reply.NotificationId);
                        return true;
                    }

                    bool Refuse(Error refusal)
                    {
                        // Logged by id and code only: an open answer is the person's own text.
                        LogReplyRejected(_log, reply.Id, reply.NotificationId, refusal.Code);

                        // A reply to a notification this instance does not hold has nowhere to
                        // say so; it is only deleted.
                        if (snapshot is not null) Reject(record, refusal);
                        return false;
                    }
                }

                var deleted = await _client.DeleteReplyAsync(reply.Id, cancellationToken).ConfigureAwait(false);
                if (deleted is Error notDeleted && notDeleted.Code != SyncErrorCodes.NotificationReplyNotFound)
                {
                    // Stop here: the reply is still listed next time, and processing it again
                    // only deletes it.
                    return notDeleted;
                }
            }

            return (accepted, rejected);
        }
    }

    /// <summary>
    /// Whether <paramref name="record"/> comes from a device paired now (ADR 0058, Phase 2),
    /// asked before the owner's gate so a reply from a revoked or unknown device never answers
    /// the notification: it stays open, and a paired device can still answer it. A reply from
    /// this desktop is paired by definition; one to a notification that is not open here is
    /// left to the gate, which rejects it for that, so a stray reply is never audited. One
    /// that is not paired is logged by its device and notification, never its text, and
    /// recorded in the audit log as the question relay records a dropped answer. A device
    /// that cannot be checked is a failure, never taken as paired. A standing read is kept in
    /// <paramref name="standings"/> for the rest of the cycle.
    /// </summary>
    private async Task<Result<bool>> FromPairedDeviceAsync(
        NotificationReplyRecord record,
        NotificationSnapshot? snapshot,
        DeviceCredential me,
        Dictionary<Guid, DeviceStanding> standings,
        CancellationToken cancellationToken)
    {
        if (_devices is null
            || record.FromDeviceId == me.DeviceId
            || snapshot is not { State: NotificationState.Open })
        {
            return true;
        }

        if (!standings.TryGetValue(record.FromDeviceId, out var standing))
        {
            try
            {
                standing = await _devices.StandingOfAsync(record.FromDeviceId, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogDeviceStandingUnreadable(_log, exception, record.FromDeviceId, record.Reply.NotificationId);

                return Result.Failure<bool>(Error.Unexpected(
                    "sync.devices_unreadable",
                    "The owner's devices could not be read, so a reply waits until they can."));
            }

            standings[record.FromDeviceId] = standing;
        }

        if (ReplyComesFromADevicePairedNow.Check(standing)) return true;

        LogReplyFromUnpairedDevice(_log, record.Reply.NotificationId, DroppedAnswerAudit.DeviceLabel(standing), record.FromDeviceId);

        await DroppedAnswerAudit.AppendAsync(
            _audit,
            _time.GetUtcNow(),
            standing,
            record.FromDeviceId,
            record.Reply.NotificationId,
            exception => LogRejectedReplyNotAudited(_log, exception, record.Reply.NotificationId),
            cancellationToken).ConfigureAwait(false);

        return false;
    }

    /// <summary>Whether this reply was handled on an earlier run whose delete did not land: it
    /// is the answer already, or it is already rejected.</summary>
    private bool AlreadyProcessed(NotificationReplyRecord record, NotificationSnapshot? snapshot) =>
        snapshot?.Answer?.ReplyId == record.Reply.Id
        || (_state.Current.Tracked.TryGetValue(record.Reply.NotificationId, out var entry)
            && entry.RejectedReplies.Any(rejection => rejection.ReplyId == record.Reply.Id));

    /// <summary>The reply as the owner's gate takes it. The device it came from is the sync
    /// device the service stamped — except this instance's own, which is named by its
    /// installation identity, so an owner-only question still takes a reply made here.</summary>
    private NotificationReply ToReply(NotificationReplyRecord record, DeviceCredential me) =>
        new(
            record.Reply.Id,
            record.Reply.NotificationId,
            record.Reply.OwnerInstanceId,
            record.FromDeviceId == me.DeviceId ? _identity.Current.Id : record.FromDeviceId,
            record.Reply.ChoiceIds ?? [],
            record.Reply.Text,
            record.Reply.RepliedAt,
            record.Reply.Note);

    private void Reject(NotificationReplyRecord record, Error error)
    {
        var id = record.Reply.NotificationId;
        var entry = _state.Current.Tracked.TryGetValue(id, out var held)
            ? held
            : new TrackedNotification(PushedState: null, Dirty: true, RejectedReplies: []);

        var rejection = new NotificationReplyRejection(
            record.Reply.Id,
            record.FromDeviceId,
            NotificationReplyReasons.For(error.Code),
            error.Code,
            error.Message,
            _time.GetUtcNow());

        Update(id, entry with
        {
            Dirty = true,
            RejectedReplies = [.. entry.RejectedReplies.Append(rejection).TakeLast(MaxRejectionsPerNotification)],
        });
    }

    private void MarkDirty(Guid id)
    {
        var entry = _state.Current.Tracked.TryGetValue(id, out var held)
            ? held
            : new TrackedNotification(PushedState: null, Dirty: true, RejectedReplies: []);

        Update(id, entry with { Dirty = true });
    }

    private void Update(Guid id, TrackedNotification entry) =>
        _state.Save(_state.Current with { Tracked = new Dictionary<Guid, TrackedNotification>(_state.Current.Tracked) { [id] = entry } });

    private void Forget(Guid id)
    {
        var tracked = new Dictionary<Guid, TrackedNotification>(_state.Current.Tracked);
        if (tracked.Remove(id)) _state.Save(_state.Current with { Tracked = tracked });
    }

    /// <summary>Forgets settled notifications the replica has expired by now.</summary>
    private void Prune()
    {
        var cutoff = _time.GetUtcNow() - SettledRetention;
        var stale = _state.Current.Tracked
            .Where(entry => !entry.Value.Dirty
                && entry.Value.PushedState is not null and not NotificationStates.Open
                && entry.Value.SettledAt is { } settled
                && settled < cutoff)
            .Select(entry => entry.Key)
            .ToList();

        if (stale.Count == 0) return;

        var tracked = new Dictionary<Guid, TrackedNotification>(_state.Current.Tracked);
        foreach (var id in stale) tracked.Remove(id);
        _state.Save(_state.Current with { Tracked = tracked });
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Leaving notification {NotificationId} out of the push, because the sync service would refuse it. {Reason}")]
    private static partial void LogNotificationLeftOutOfPush(ILogger logger, Guid notificationId, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Screenshot {Index} of notification {NotificationId} is gone from disk, unreadable or past its bound; it is left out of the push.")]
    private static partial void LogScreenshotUnreadable(ILogger logger, Guid notificationId, int index);

    [LoggerMessage(Level = LogLevel.Information, Message = "Screenshot {Index} of notification {NotificationId} is held open by another program; the notification waits for the next cycle.")]
    private static partial void LogScreenshotBusy(ILogger logger, Guid notificationId, int index);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Screenshot {Index} of notification {NotificationId} is still held open by another program; it is left out of the push.")]
    private static partial void LogScreenshotBusyLeftOut(ILogger logger, Guid notificationId, int index);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The attachment store refused screenshot {Index} of notification {NotificationId} ({Code}); it is left out of the push.")]
    private static partial void LogScreenshotRefused(ILogger logger, Guid notificationId, int index, string code);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Screenshot {Index} of notification {NotificationId} did not upload ({Code}); the notification waits for the next cycle.")]
    private static partial void LogScreenshotUploadFailed(ILogger logger, Guid notificationId, int index, string code);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The sync service did not find the screenshots notification {NotificationId} names, so it was not written; they are uploaded again next cycle.")]
    private static partial void LogNotificationAttachmentsMissing(ILogger logger, Guid notificationId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The sync service holds notification {NotificationId} under another owner instance, so it was not written.")]
    private static partial void LogNotificationNotOwned(ILogger logger, Guid notificationId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not work out which repository {Count} notifications are about; they are pushed as not known.")]
    private static partial void LogRepositoriesUnresolved(ILogger logger, Exception exception, int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Rejected reply {ReplyId} to notification {NotificationId}: {Code}.")]
    private static partial void LogReplyRejected(ILogger logger, Guid replyId, Guid notificationId, string code);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not check whether device {Device}, which replied to notification {NotificationId}, is paired; the reply is read again next cycle.")]
    private static partial void LogDeviceStandingUnreadable(ILogger logger, Exception exception, Guid device, Guid notificationId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The reply to notification {NotificationId} came from {Standing} {Device}; it is rejected and the notification stays open.")]
    private static partial void LogReplyFromUnpairedDevice(ILogger logger, Guid notificationId, string standing, Guid device);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The rejected reply to notification {NotificationId} was not written to the audit log.")]
    private static partial void LogRejectedReplyNotAudited(ILogger logger, Exception exception, Guid notificationId);
}
