namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>UngroupLists</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>UngroupListsHandler</c> (local ADR 0085 §6, §7).</summary>
public static class UngroupLists
{
    /// <summary>Dissolves a group: its lists move to the top level, after the
    /// lists already there, and the group is deleted. Nothing is lost — a group
    /// holds nothing but lists.</summary>
    public sealed record Command(Guid GroupId);
}
