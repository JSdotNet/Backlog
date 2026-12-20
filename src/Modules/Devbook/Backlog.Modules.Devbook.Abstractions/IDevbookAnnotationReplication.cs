namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// The port the annotation exchange hands another device's copy of a remark to (local
/// ADR 0085 §10). The exchange reduces a page to one copy per remark and routes it here; which
/// copy wins against the one this device holds is Devbook's to decide, and the copy is written
/// through <see cref="IDevbookAnnotationStore.Apply"/> when it does.
/// </summary>
public interface IDevbookAnnotationReplication
{
    /// <summary>Offers a remark that arrived from another device, stamps included. Written,
    /// and answered true, when it is a later version than this device's copy or this device
    /// holds none; a remark is never moved backwards.</summary>
    bool Offer(DevbookAnnotation copy);
}
