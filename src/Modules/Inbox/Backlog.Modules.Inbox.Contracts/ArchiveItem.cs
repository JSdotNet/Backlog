namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>ArchiveItem</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>ArchiveItemHandler</c> (local ADR 0085 §6, §7).</summary>
public static class ArchiveItem
{
    /// <summary>Dismisses an item. The one triage outcome that creates nothing in
    /// another context; when the item came from the replica, the aggregate flags
    /// it for the outbox so the phone stops offering it. With
    /// <paramref name="DuplicateOf"/> it is dismissed as the same capture as that
    /// item — "Archive as duplicate of…" — and remembers which: the item at the
    /// root of that one's own duplicate chain, when it is itself a duplicate, and
    /// refused as <c>inbox.duplicate.circular</c> when the chain leads back here.</summary>
    public sealed record Command(Guid Id, Guid? DuplicateOf = null);
}
