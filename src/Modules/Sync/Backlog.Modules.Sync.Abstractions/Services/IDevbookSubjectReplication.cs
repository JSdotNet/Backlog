using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.Abstractions.Services;

/// <summary>
/// The port the devbook subject exchange reads this device's subject states from and hands
/// other devices' states to (local ADR 0074 §2), as <see cref="IAnnotationReplication"/> is for
/// remarks. Devbook answers it in its adapters: the wire shape is mapped there, and whether an
/// arriving state can be filed, and whether it replaces the one this device holds, is Devbook's
/// rule. The exchange reduces a page to one copy per subject and never looks inside one.
/// </summary>
public interface IDevbookSubjectReplication
{
    /// <summary>Every subject state changed on this device after <paramref name="watermark"/>,
    /// as the documents the push sends, in the order the store lists them.</summary>
    IReadOnlyList<DevbookSubjectChange> ListChangedSince(DateTimeOffset watermark);

    /// <summary>Offers a subject document that arrived from another device. Written, and
    /// answered true, when this device can file it under its subject and it is a later
    /// version than this device's copy or this device holds none; a document this device
    /// cannot file is skipped, never thrown on, and answered false.</summary>
    bool Offer(DevbookSubjectChange change);
}
