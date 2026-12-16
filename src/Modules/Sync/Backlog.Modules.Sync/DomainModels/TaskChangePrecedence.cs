using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sync.DomainModels;

/// <summary>
/// Whether a pushed copy of a task document may replace the one the replica
/// holds; both task replica adapters call it.
/// </summary>
/// <remarks>Rule: .devbook/domain/sync/domain.invariants.md#invariant-the-later-stamp-wins-and-a-tombstone-wins-a-tie;
/// captures: .devbook/domain/capture/domain.invariants.md#invariant-a-captures-tombstone-is-final</remarks>
public static class TaskChangePrecedence
{
    /// <summary>The capture document kind — the literal
    /// <c>CaptureInboxItemCommandHandler.CaptureType</c> writes, repeated here
    /// rather than referenced so this rule does not reach into a feature slice.</summary>
    private const string CaptureType = "capture";

    /// <summary>
    /// A capture's tombstone is final (local ADR 0079; <c>.devbook/domain/capture/domain.invariants.md</c>):
    /// the stamps may decide a pair of versions only when it is not a capture tombstone against a
    /// live capture. Refused, the tombstone wins in both directions.
    /// </summary>
    public static readonly Guard<(TaskChange Inbound, TaskChange Stored)> CaptureTombstoneIsFinal =
        Rule.Guard<(TaskChange Inbound, TaskChange Stored)>(
            "capture.capture.tombstone-is-final",
            pair => !(IsCapture(pair.Inbound) && IsCapture(pair.Stored)
                && (pair.Inbound.DeletedAt is null) != (pair.Stored.DeletedAt is null)),
            "Between a capture tombstone and a live capture the tombstone wins, whatever the stamps.");

    /// <summary>True when <paramref name="inbound"/> is a later version than
    /// <paramref name="stored"/> and should be written over it.</summary>
    public static bool Supersedes(TaskChange inbound, TaskChange stored)
    {
        ArgumentNullException.ThrowIfNull(inbound);
        ArgumentNullException.ThrowIfNull(stored);

        if (!CaptureTombstoneIsFinal.Check((inbound, stored)))
        {
            return inbound.DeletedAt is not null;
        }

        return LaterStampWins.Check(new ReplicaVersion(inbound.UpdatedAt, inbound.DeletedAt is not null, stored.UpdatedAt, stored.DeletedAt is not null));
    }

    /// <summary>
    /// The later stamp wins, and a tombstone wins a tie (local ADR 0079;
    /// <c>.devbook/domain/sync/domain.invariants.md</c>): a pushed copy replaces the stored one only
    /// when its device stamp is later, or the stamps tie and it is the stored live copy's
    /// tombstone. An identical pair is the same version twice and writes nothing. Shared with
    /// <see cref="AnnotationChangePrecedence"/>, which holds the same rule over annotations.
    /// </summary>
    public static readonly Guard<ReplicaVersion> LaterStampWins = Rule.Guard<ReplicaVersion>(
        "sync.change-precedence.later-stamp-wins",
        pair => pair.InboundStamp != pair.StoredStamp
            ? pair.InboundStamp > pair.StoredStamp
            // Same stamp: only a deletion of the very version held says anything new.
            : pair.InboundIsTombstone && !pair.StoredIsTombstone,
        "The pushed copy is not later than the one stored.");

    private static bool IsCapture(TaskChange change) =>
        string.Equals(change.Task.Type, CaptureType, StringComparison.Ordinal);
}
