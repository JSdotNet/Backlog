using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.Abstractions.Services;

/// <summary>
/// The port the annotation exchange reads this device's remarks from and hands other devices'
/// remarks to (local ADR 0074 §2), as <see cref="ITaskReplication"/> is for tasks. Devbook
/// answers it in its adapters: the wire shape is mapped there, and which copy wins against the
/// one this device holds is Devbook's rule. The exchange reduces a page to one copy per remark
/// and never looks inside one.
/// </summary>
public interface IAnnotationReplication
{
    /// <summary>Every remark changed on this device after <paramref name="watermark"/>,
    /// tombstones included and drafts left out, as the documents the push sends, in the order
    /// the store lists them.</summary>
    IReadOnlyList<AnnotationChange> ListChangedSince(DateTimeOffset watermark);

    /// <summary>Offers a remark document that arrived from another device. Written, and
    /// answered true, when it is a later version than this device's copy or this device holds
    /// none; a remark is never moved backwards.</summary>
    bool Offer(AnnotationChange change);
}
