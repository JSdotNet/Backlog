using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;

namespace Backlog.Modules.Sync.Ports;

/// <summary>
/// Where an owner's task documents are kept while they travel between that
/// person's devices. Implemented outside, so the module names no storage.
/// <para>
/// It never filters, searches, sorts by a caller's key or projects a document: no query
/// serves a UI out of the replica (local ADR 0005 §Storage). <see cref="ListCaptures"/> is
/// the one exception, the inbox, which has no local counterpart to disagree with.
/// </para>
/// <para>
/// Every method takes the owner, from the caller's validated token; nothing underneath
/// re-checks it (local ADR 0005 §Identity).
/// </para>
/// </summary>
public interface ITaskReplica
{
    /// <summary>
    /// Writes a batch of changes and answers how many were taken. Whole-document
    /// last-write-wins with one refusal and no merge: a change that is not a
    /// later version than the document already held — by
    /// <see cref="TaskChangePrecedence"/> — is dropped whole, neither written
    /// nor counted, so a push can never move a document backwards. The scope's
    /// device id is stamped on each one written so a client can recognise its
    /// own echo on the way back.
    /// </summary>
    Task<int> Upsert(OwnerScope scope, IReadOnlyList<TaskChange> changes, CancellationToken cancellationToken = default);

    /// <summary>
    /// One page of this owner's change feed, from <paramref name="cursor"/> or
    /// from the beginning when it is null. Beginning rather than now: a newly
    /// paired device has to receive the tasks the owner already has, and there is
    /// no separate bootstrap path in the model.
    /// </summary>
    Task<TaskReplicaPage> ReadChanges(
        OwnerId owner,
        TaskReplicaCursor? cursor,
        int maxItems,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The owner's live captures — documents that are not tombstoned and carry
    /// the capture kind token — newest first by the task's own creation time.
    /// The inbox is the one view the service answers out of the replica, and it
    /// reads exactly two fields of the payload to do it.
    /// </summary>
    Task<IReadOnlyList<TaskChangeRecord>> ListCaptures(OwnerId owner, CancellationToken cancellationToken = default);

    /// <summary>
    /// One document by id, or null. Scoped to the owner, so an id belonging to
    /// somebody else is indistinguishable from an id that never existed — the
    /// lookup starts from the owner and never sees it.
    /// </summary>
    Task<TaskChangeRecord?> Find(OwnerId owner, Guid id, CancellationToken cancellationToken = default);
}
