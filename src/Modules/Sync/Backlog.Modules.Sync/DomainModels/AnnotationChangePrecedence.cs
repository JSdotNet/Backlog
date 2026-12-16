using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.DomainModels;

/// <summary>
/// Whether a pushed copy of an annotation document may replace the one the
/// replica holds; both annotation adapters call it.
/// </summary>
/// <remarks>Rule: .devbook/domain/sync/domain.invariants.md#invariant-the-later-stamp-wins-and-a-tombstone-wins-a-tie;
/// why a copy per feed: .devbook/domain/sync/domain.md#change-precedence</remarks>
public static class AnnotationChangePrecedence
{
    /// <summary>True when <paramref name="inbound"/> is a later version than
    /// <paramref name="stored"/> and should be written over it.</summary>
    public static bool Supersedes(AnnotationChange inbound, AnnotationChange stored)
    {
        ArgumentNullException.ThrowIfNull(inbound);
        ArgumentNullException.ThrowIfNull(stored);

        // The task replica's rule, by its id (local ADR 0079): the two change records share a
        // shape and not a type, so the stamps and tombstones are handed over as a pair.
        return TaskChangePrecedence.LaterStampWins.Check(
            new ReplicaVersion(inbound.UpdatedAt, inbound.DeletedAt is not null, stored.UpdatedAt, stored.DeletedAt is not null));
    }
}
