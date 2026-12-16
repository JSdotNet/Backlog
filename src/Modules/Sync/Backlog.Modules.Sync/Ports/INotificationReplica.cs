using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;

namespace Backlog.Modules.Sync.Ports;

/// <summary>
/// Where an owner's notifications and the replies to them are kept while they travel between
/// that person's devices (local ADR 0039 §3). Implemented outside, so the module names no storage.
/// <para>
/// Two collections behind one port, because a reply is stored only against a notification this
/// owner's replica holds. The notification side is a relay with a change feed; the reply side
/// is a mailbox the owner instance lists and empties, so there is no cursor to keep.
/// </para>
/// <para>
/// The sync device that last wrote a notification speaks for its owner instance: it alone may
/// list and delete that instance's replies.
/// Term: .devbook/domain/notifications/domain.md#owner-instance
/// </para>
/// <para>
/// Every method takes the owner from the caller's validated token, and nothing underneath
/// re-checks it (local ADR 0005 §Identity), so a reply is stored in the caller's own partition
/// or not at all.
/// Rule: .devbook/domain/notifications/domain.invariants.md#invariant-a-reply-comes-from-the-same-owner
/// </para>
/// </summary>
public interface INotificationReplica
{
    /// <summary>
    /// Writes a batch of notifications. Each one is written when the replica does not hold it
    /// yet, or holds it under the same owner instance and no later than this change; the
    /// writing device is recorded as the one that speaks for that instance. A notification held
    /// under another owner instance is not written and is named in
    /// <see cref="NotificationUpsertResult.NotOwned"/>. A change older than the one held is
    /// dropped and not counted.
    /// <para>
    /// A written change the replica did not hold, or that moves its state, is also named in
    /// <see cref="NotificationUpsertResult.Transitions"/>, the changes a phone is pushed
    /// (local ADR 0039 §4); a re-push in the state held is no transition. A batch that faults
    /// part way reports none, and its retry pushes nothing: a lost push costs a buzz, never data.
    /// </para>
    /// </summary>
    Task<NotificationUpsertResult> Upsert(OwnerScope scope, IReadOnlyList<NotificationChange> changes, CancellationToken cancellationToken = default);

    /// <summary>One page of this owner's notification feed, from <paramref name="cursor"/> or
    /// from the beginning when it is null.</summary>
    Task<NotificationReplicaPage> ReadChanges(OwnerId owner, NotificationReplicaCursor? cursor, int maxItems, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores a reply from the caller's device. Refused as
    /// <see cref="NotificationReplyStoreOutcome.NotificationNotFound"/> when this owner's replica
    /// holds no such notification, or holds it under another owner instance than the reply
    /// names. A reply id already stored is not stored again.
    /// </summary>
    Task<NotificationReplyStoreOutcome> StoreReply(OwnerScope scope, NotificationReplyPost reply, CancellationToken cancellationToken = default);

    /// <summary>The replies addressed to <paramref name="ownerInstanceId"/>, in the order the
    /// replica took them, at most <paramref name="maxItems"/> — or none when the caller's device
    /// does not speak for that instance.</summary>
    Task<IReadOnlyList<NotificationReplyRecord>> ListReplies(OwnerScope scope, Guid ownerInstanceId, int maxItems, CancellationToken cancellationToken = default);

    /// <summary>Deletes one reply, and says whether there was one to delete. A reply addressed
    /// to an instance the caller's device does not speak for is left alone.</summary>
    Task<bool> DeleteReply(OwnerScope scope, Guid replyId, CancellationToken cancellationToken = default);
}

/// <summary>What a notification push did: how many were written, which were not because they
/// belong to another owner instance, and which of the written ones were published now or moved
/// state.</summary>
/// <param name="Accepted">How many changes were written.</param>
/// <param name="NotOwned">The ids held under another owner instance, not written.</param>
/// <param name="Transitions">The written changes that were new to the replica or moved the
/// state it held, in the order the push carried them.</param>
public sealed record NotificationUpsertResult(int Accepted, IReadOnlyList<Guid> NotOwned, IReadOnlyList<NotificationChange> Transitions);

/// <summary>What storing a reply did.</summary>
public enum NotificationReplyStoreOutcome
{
    /// <summary>Stored now.</summary>
    Stored,

    /// <summary>A reply with that id was already stored; nothing changed.</summary>
    AlreadyStored,

    /// <summary>Refused: this owner's replica holds no such notification under that owner
    /// instance.</summary>
    NotificationNotFound
}
