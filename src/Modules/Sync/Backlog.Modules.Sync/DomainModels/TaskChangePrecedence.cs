using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sync.DomainModels;

/// <summary>
/// Whether a pushed copy of a task document may replace the one the replica
/// holds.
/// <para>
/// <b>A push may never move a document backwards.</b> Every device pushes
/// everything above its own watermark, and a document it <em>received</em> sits
/// above that watermark exactly as one it edited does — so each device echoes
/// every document it pulled, once, on its next push. Under a blind upsert that
/// echo replaced whatever the replica had learned in between: a tombstone one
/// machine had pushed came back as the live copy the other machine was still
/// holding, and an edit made on one machine was reverted to the copy the other
/// had pulled an hour earlier. The desktop then took the older copy over its own
/// pushed one, because .devbook/arc42/adr/0005 makes the replica authoritative for
/// anything a device has already sent.
/// </para>
/// <para>
/// The rule is on the device stamp and not on arrival order, because an echo
/// carries the stamp of the version it is echoing — it is the one thing that
/// says "this is not new" whatever the pushing device's clock reads. On a tie a
/// tombstone beats the live copy it replaced, and an identical pair is the same
/// version twice and changes nothing. What this costs is the genuine race the
/// ADR ordered by arrival: two machines editing one task in the same interval
/// now resolve to the later-stamped edit rather than the later-uploaded one.
/// Both lose one edit; only one of them also loses every deletion.
/// </para>
/// <para>
/// Shared by both replica adapters so the in-memory store every endpoint test
/// runs against and the Cosmos store the service deploys with cannot disagree
/// about what a stale push is.
/// </para>
/// <para>
/// <b>A capture's tombstone is final.</b> Between a live capture and a capture
/// tombstone the tombstone wins whatever the stamps say. The phone may edit a
/// capture until the desktop decides it, and the desktop stamps its tombstone
/// when it decides: an edit landing in between is stamped later than the
/// tombstone still on its way, and by stamps alone that tombstone would be
/// refused and the capture would wait on the phone for ever. The other half
/// keeps it dead: another device's echo of the edited copy, stamped after the
/// tombstone, is refused rather than bringing the capture back. Nothing makes a
/// capture live again on purpose — a resent capture writes nothing — so the rule
/// costs no legitimate write. A note or a task keeps the stamp rule, because
/// both are restored on purpose.
/// </para>
/// </summary>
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
