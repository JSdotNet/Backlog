namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>DeleteList</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>DeleteListHandler</c> (local ADR 0085 §6, §7).</summary>
public static class DeleteList
{
    /// <summary>Deletes a list; the items in it return to the unfiled inbox.
    /// The app confirms before it gets here.</summary>
    public sealed record Command(Guid ListId);
}
