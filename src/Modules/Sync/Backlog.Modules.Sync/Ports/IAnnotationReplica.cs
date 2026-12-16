using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;

namespace Backlog.Modules.Sync.Ports;

/// <summary>
/// Where an owner's Devbook annotations are kept while they travel between that
/// person's devices; implemented outside, so the module names no storage.
/// <para>
/// The same two operations <see cref="ITaskReplica"/> relays with and nothing beside them:
/// the desktop's store is the system of record (local ADR 0005 §Storage, local ADR 0011).
/// </para>
/// <para>
/// Every method takes the owner, from the caller's validated token; nothing underneath
/// re-checks it (local ADR 0005 §Identity).
/// </para>
/// </summary>
public interface IAnnotationReplica
{
    /// <summary>Writes a batch of changes and answers how many were taken.
    /// Whole-document last-write-wins with one refusal and no merge: a change
    /// that is not a later version than the document already held — by
    /// <see cref="AnnotationChangePrecedence"/> — is dropped whole, neither
    /// written nor counted, so a push can never move a document backwards. The
    /// scope's device id is stamped on each one written so a client can
    /// recognise its own echo on the way back.</summary>
    Task<int> Upsert(OwnerScope scope, IReadOnlyList<AnnotationChange> changes, CancellationToken cancellationToken = default);

    /// <summary>One page of this owner's change feed, from <paramref name="cursor"/>
    /// or from the beginning when it is null — which is what a freshly paired
    /// device asks for, there being no separate bootstrap path.</summary>
    Task<AnnotationReplicaPage> ReadChanges(
        OwnerId owner,
        AnnotationReplicaCursor? cursor,
        int maxItems,
        CancellationToken cancellationToken = default);
}
