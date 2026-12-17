using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.DomainModels;

/// <summary>
/// Whether a pushed copy of a knowledge event or series may replace the one the replica
/// holds; both knowledge event adapters call it.
/// </summary>
/// <remarks>Rule: .devbook/domain/sync/domain.invariants.md#invariant-a-knowledge-events-later-stamp-wins-alone;
/// why a copy per feed: .devbook/domain/sync/domain.md#change-precedence</remarks>
public static class KnowledgeEventChangePrecedence
{
    /// <summary>True when <paramref name="inbound"/> is a later version than
    /// <paramref name="stored"/> and should be written over it, whole.</summary>
    public static bool Supersedes(KnowledgeEventChange inbound, KnowledgeEventChange stored)
    {
        ArgumentNullException.ThrowIfNull(inbound);
        ArgumentNullException.ThrowIfNull(stored);

        return inbound.UpdatedAt > stored.UpdatedAt;
    }
}
