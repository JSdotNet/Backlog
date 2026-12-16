using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;

namespace Backlog.Modules.Sync.Ports;

/// <summary>
/// Where an owner's devbook subject states are kept while they travel between that person's
/// devices (local ADR 0044 §7). Implemented outside, as <see cref="IAnnotationReplica"/> is,
/// with the same two operations; the desktop's subject state store is the system of record.
/// <para>
/// Every method takes the owner, from the caller's validated token; nothing underneath
/// re-checks it (local ADR 0005 §Identity).
/// </para>
/// </summary>
public interface IDevbookSubjectReplica
{
    /// <summary>Writes a batch of changes and answers how many were taken. A
    /// change that is not a later version than the document already held — by
    /// <see cref="DevbookSubjectChangePrecedence"/> — is dropped whole, neither
    /// written nor counted. The scope's device id is stamped on each one written
    /// so a client can recognise its own echo.</summary>
    Task<int> Upsert(OwnerScope scope, IReadOnlyList<DevbookSubjectChange> changes, CancellationToken cancellationToken = default);

    /// <summary>One page of this owner's change feed, from
    /// <paramref name="cursor"/> or from the beginning when it is null.</summary>
    Task<DevbookSubjectReplicaPage> ReadChanges(
        OwnerId owner,
        DevbookSubjectReplicaCursor? cursor,
        int maxItems,
        CancellationToken cancellationToken = default);
}
