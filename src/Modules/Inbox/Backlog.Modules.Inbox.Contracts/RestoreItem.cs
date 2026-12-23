namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>RestoreItem</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>RestoreItemHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RestoreItem
{
    /// <summary>Takes an archive back: the item is unprocessed again and
    /// nobody's duplicate. The way back from Archive and "Archive as duplicate
    /// of…" — the session undo history's, and only that: an
    /// archived item has no Restore of its own on screen.</summary>
    public sealed record Command(Guid Id);
}
