using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;

namespace Backlog.Modules.Sync.Ports;

/// <summary>
/// Where an owner's factory configurations — one record per repository and record kind —
/// are kept while they travel between that person's desktops (local ADR 0079 §1). Declared
/// here and implemented outside, as <see cref="IDevbookSubjectReplica"/> is, with the same
/// two operations and nothing beside them: the desktop's Factory store is the system of
/// record, and this is a relay.
/// <para>
/// Every method takes the owner, and the owner comes from the caller's validated token.
/// Nothing underneath re-checks it (.devbook/arc42/adr/0005 §Identity).
/// </para>
/// </summary>
public interface IFactoryConfigurationReplica
{
    /// <summary>Writes a batch of changes and answers how many were taken. A change that is
    /// not a later version than the document already held — by
    /// <see cref="FactoryConfigurationChangePrecedence"/> — is dropped whole, neither written
    /// nor counted. The scope's device id is stamped on each one written so a client can
    /// recognise its own echo.</summary>
    Task<int> Upsert(OwnerScope scope, IReadOnlyList<FactoryConfigurationChange> changes, CancellationToken cancellationToken = default);

    /// <summary>One page of this owner's change feed, from <paramref name="cursor"/> or from
    /// the beginning when it is null.</summary>
    Task<FactoryConfigurationReplicaPage> ReadChanges(
        OwnerId owner,
        FactoryConfigurationReplicaCursor? cursor,
        int maxItems,
        CancellationToken cancellationToken = default);
}
