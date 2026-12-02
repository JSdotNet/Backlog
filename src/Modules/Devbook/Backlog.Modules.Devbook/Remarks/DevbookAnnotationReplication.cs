using Backlog.Modules.Devbook.Abstractions;

namespace Backlog.Modules.Devbook.Remarks;

/// <summary>
/// Devbook's rule for a remark that arrived from another device (local ADR 0074 §3): an
/// arriving version wins only when it is a later version — newer by <c>UpdatedAt</c>, or a
/// tombstone of the very version held. Word for word the replica's
/// <c>AnnotationChangePrecedence.Supersedes</c>, over the local remark: a pull may never move
/// a remark backwards, exactly as a push may not. An older version is refused whatever the push
/// watermark says, so a local edit still waiting to be pushed is kept, and so is a remark this
/// device has already pushed.
/// </summary>
public sealed class DevbookAnnotationReplication : IDevbookAnnotationReplication
{
    private readonly IDevbookAnnotationStore _store;

    public DevbookAnnotationReplication(IDevbookAnnotationStore store)
    {
        ArgumentNullException.ThrowIfNull(store);

        _store = store;
    }

    /// <inheritdoc />
    public bool Offer(DevbookAnnotation copy)
    {
        ArgumentNullException.ThrowIfNull(copy);

        if (!ShouldApply(copy, _store.Find(copy.Id))) return false;

        _store.Apply(copy);

        return true;
    }

    /// <summary>The decision on its own, static and pure so it can be asserted.</summary>
    public static bool ShouldApply(DevbookAnnotation inbound, DevbookAnnotation? local)
    {
        ArgumentNullException.ThrowIfNull(inbound);

        if (local is null) return true;

        if (inbound.UpdatedAt != local.UpdatedAt)
        {
            return inbound.UpdatedAt > local.UpdatedAt;
        }

        // Same stamp: only a deletion of the very version held says anything new. A tombstone
        // and the live remark it replaced can share an UpdatedAt only if one of them never
        // happened, so the pair is read together.
        return inbound.DeletedAt is not null && local.DeletedAt is null;
    }
}
