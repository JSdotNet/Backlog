namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>ResurfaceItem</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>ResurfaceItemHandler</c> (local ADR 0085 §6, §7).</summary>
public static class ResurfaceItem
{
    /// <summary>Returns a deferred item to the queue now, whatever its review date —
    /// the only way back for a deferral that has none.</summary>
    public sealed record Command(Guid Id);
}
