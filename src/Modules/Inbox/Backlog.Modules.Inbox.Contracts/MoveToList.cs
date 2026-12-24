namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>MoveToList</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>MoveToListHandler</c> (local ADR 0085 §6, §7).</summary>
public static class MoveToList
{
    /// <summary>Files an item in a list, or back in the unfiled inbox with null.</summary>
    public sealed record Command(Guid Id, Guid? ListId);
}
