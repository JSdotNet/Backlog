using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sync.DomainModels;

/// <summary>
/// Whether a pushed copy of a devbook subject's state may replace the one the
/// replica holds; both devbook subject adapters call it.
/// </summary>
/// <remarks>Rule: .devbook/domain/sync/domain.invariants.md#invariant-a-devbook-subjects-later-stamp-wins-alone;
/// why a copy per feed: .devbook/domain/sync/domain.md#change-precedence</remarks>
public static class DevbookSubjectChangePrecedence
{
    /// <summary>True when <paramref name="inbound"/> is a later version than
    /// <paramref name="stored"/> and should be written over it, whole.</summary>
    public static bool Supersedes(DevbookSubjectChange inbound, DevbookSubjectChange stored)
    {
        ArgumentNullException.ThrowIfNull(inbound);
        ArgumentNullException.ThrowIfNull(stored);

        return LaterStampWinsAlone.Check((inbound.UpdatedAt, stored.UpdatedAt));
    }

    /// <summary>
    /// A devbook subject's later stamp wins alone (local ADR 0079;
    /// <c>.devbook/domain/sync/domain.invariants.md</c>): a pushed copy replaces the stored one only
    /// when its device stamp is later, and a tie writes nothing. No tombstone takes part.
    /// </summary>
    public static readonly Guard<(DateTimeOffset Inbound, DateTimeOffset Stored)> LaterStampWinsAlone =
        Rule.Guard<(DateTimeOffset Inbound, DateTimeOffset Stored)>(
            "sync.change-precedence.devbook-subject-later-stamp-wins-alone",
            stamps => stamps.Inbound > stamps.Stored,
            "The pushed subject state is not later than the one stored.");
}
