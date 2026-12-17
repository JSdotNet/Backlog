using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;

namespace Backlog.Modules.Sync.Ports;

/// <summary>
/// Where an owner's session records are kept while they travel between that person's machines;
/// implemented outside, so the module names no storage. There is no lookup, listing or update:
/// the fleet view is answered from the reading device's own session log. Every method takes the
/// owner from the caller's validated token, and nothing underneath re-checks it.
/// </summary>
/// <remarks>Decision: local ADR 0005 §Session records</remarks>
/// <remarks>Decision: local ADR 0005 §Identity</remarks>
public interface ISessionReplica
{
    /// <summary>
    /// Appends a batch of this machine's records and answers how many were taken. The machine id is the
    /// scope's, never the batch's, so no record can be attributed to a machine other than the caller.
    /// Re-pushing a session replaces that machine's own record for it and moves it to the end of the
    /// feed; it never touches another machine's record.
    /// </summary>
    /// <remarks>Term: .devbook/domain/sync/domain.md#session-record-key</remarks>
    /// <remarks>Decision: local ADR 0005 §Session records</remarks>
    Task<int> Append(OwnerScope scope, IReadOnlyList<SessionRecord> records, CancellationToken cancellationToken = default);

    /// <summary>
    /// One page of this owner's session feed, from <paramref name="cursor"/> or
    /// from the beginning when it is null. Beginning rather than now: a newly
    /// paired device has to receive the session history the owner already has,
    /// and there is no separate bootstrap path in the model.
    /// </summary>
    Task<SessionReplicaPage> ReadChanges(
        OwnerId owner,
        SessionReplicaCursor? cursor,
        int maxItems,
        CancellationToken cancellationToken = default);
}
