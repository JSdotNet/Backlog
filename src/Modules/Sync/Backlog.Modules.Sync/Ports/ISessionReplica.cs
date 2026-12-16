using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;

namespace Backlog.Modules.Sync.Ports;

/// <summary>
/// Where an owner's session records are kept while they travel between that
/// person's machines. Implemented outside, so the module names no storage.
/// <para>
/// No <c>Find</c> and no listing: nothing queries session records, and the fleet view is
/// answered from the reading device's own session log (local ADR 0005 §Storage).
/// </para>
/// <para>
/// Two operations, neither an update: session records are single-writer and append-only
/// (local ADR 0005 §Session records).
/// </para>
/// <para>
/// Every method takes the owner, from the caller's validated token; nothing underneath
/// re-checks it (local ADR 0005 §Identity).
/// </para>
/// </summary>
public interface ISessionReplica
{
    /// <summary>
    /// Appends a batch of this machine's records and answers how many were
    /// taken.
    /// <para>
    /// The machine id is the scope's and never the batch's — no <see cref="SessionRecord"/>
    /// carries one — so no record can be attributed to a machine other than the caller.
    /// </para>
    /// <para>
    /// Re-pushing a session replaces that machine's own record for it and moves it to the end
    /// of the feed; it never touches another machine's record, and nothing here deletes one
    /// (local ADR 0005 §Session records).
    /// </para>
    /// </summary>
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
