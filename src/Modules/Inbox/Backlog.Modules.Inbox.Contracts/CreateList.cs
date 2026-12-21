namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>CreateList</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>CreateListHandler</c> (local ADR 0085 §6, §7).</summary>
public static class CreateList
{
    /// <summary>A new list, at the top level or inside a group. Named uniquely
    /// among its siblings without regard to case, and placed after them.</summary>
    public sealed record Command(string Name, Guid? GroupId = null);
}
