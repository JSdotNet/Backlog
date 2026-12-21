namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>DeferItem</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>DeferItemHandler</c> (local ADR 0085 §6, §7).</summary>
public static class DeferItem
{
    /// <summary>Puts an item aside until <paramref name="Until"/>, or with no date
    /// until a person brings it back. Sent again on a deferred item, it changes the
    /// review date.</summary>
    public sealed record Command(Guid Id, DateOnly? Until);
}
