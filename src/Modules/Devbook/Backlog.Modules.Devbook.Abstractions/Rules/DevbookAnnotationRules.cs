using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Devbook.Abstractions.Rules;

/// <summary>
/// The rules a Remark (<see cref="DevbookAnnotation"/>) is held to as it is changed, stored and
/// replicated, one per invariant of <c>.devbook/domain/devbook/domain.invariants.md#remark</c>
/// (local ADR 0079). The record has no behaviour of its own: the annotation store, the
/// replication and the replica documents apply these rules, so each id is the chapter's
/// <c>rule:</c> and the <c>[ProofFact]</c> that proves it. The one rule only the sync session
/// can keep — a remark the service would refuse — is declared on that session.
/// </summary>
public static class DevbookAnnotationRules
{
    /// <summary>Editing, resolving or deleting stamps the remark later than the copy it changed,
    /// even one that arrived from a device whose clock runs ahead.</summary>
    public static readonly Effect ChangeStampsLater = Rule.Effect("devbook.remark.change-stamps-later");

    /// <summary>
    /// An arriving copy replaces the one held only when it is the newer version: when nothing is
    /// held, when it is stamped later, or, at the same stamp, when it is the deletion of the live
    /// remark held.
    /// </summary>
    public static readonly Guard<(DevbookAnnotation Arriving, DevbookAnnotation? Held)> NewerVersionWins =
        Rule.Guard<(DevbookAnnotation Arriving, DevbookAnnotation? Held)>(
            "devbook.remark.newer-version-wins",
            copies => IsNewer(copies.Arriving, copies.Held),
            copies => $"Remark {copies.Arriving.Id} stamped {copies.Arriving.UpdatedAt:O} is no newer than the copy held.");

    /// <summary>Deleting a written remark leaves a tombstone: only a draft is removed outright.</summary>
    public static readonly Guard<DevbookAnnotation> DeletionLeavesTombstone = Rule.Guard<DevbookAnnotation>(
        "devbook.remark.deletion-leaves-tombstone",
        remark => remark.IsDraft,
        remark => $"Remark {remark.Id} has been written, so deleting it leaves a tombstone.");

    /// <summary>A draft stays on this device: it is never offered to a push.</summary>
    public static readonly Guard<DevbookAnnotation> DraftStaysOnDevice = Rule.Guard<DevbookAnnotation>(
        "devbook.remark.draft-stays-on-device",
        remark => !remark.IsDraft,
        remark => $"Remark {remark.Id} is a draft and stays on this device.");

    /// <summary>A deletion replicates without the remark's body or its quote: both travel only
    /// with a live remark.</summary>
    public static readonly Guard<DevbookAnnotation> DeletionCarriesNoBody = Rule.Guard<DevbookAnnotation>(
        "devbook.remark.deletion-carries-no-body",
        remark => remark.DeletedAt is null,
        remark => $"Remark {remark.Id} is deleted, so its body and quote do not travel.");

    /// <summary>A remark is never written into a repository: its file is named for the alias
    /// and kept under the store's own folder, whatever the alias says.</summary>
    public static readonly Effect NeverWrittenIntoARepository = Rule.Effect("devbook.remark.never-written-into-a-repository");

    /// <summary>An import never overwrites a remark the store holds, a tombstone included.</summary>
    public static readonly Guard<DevbookAnnotation?> ImportNeverOverwrites = Rule.Guard<DevbookAnnotation?>(
        "devbook.remark.import-never-overwrites",
        held => held is null,
        held => $"The store already holds remark {held?.Id}; an import leaves it as it is.");

    /// <summary>An imported remark keeps its authored stamps rather than the store's clock.</summary>
    public static readonly Effect ImportKeepsAuthoredTime = Rule.Effect("devbook.remark.import-keeps-authored-time");

    private static bool IsNewer(DevbookAnnotation arriving, DevbookAnnotation? held)
    {
        if (held is null) return true;

        if (arriving.UpdatedAt != held.UpdatedAt)
        {
            return arriving.UpdatedAt > held.UpdatedAt;
        }

        // Same stamp: only a deletion of the very version held says anything new. A tombstone
        // and the live remark it replaced can share an UpdatedAt only if one of them never
        // happened, so the pair is read together.
        return arriving.DeletedAt is not null && held.DeletedAt is null;
    }
}
