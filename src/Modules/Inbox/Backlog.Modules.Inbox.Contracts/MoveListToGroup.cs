namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>MoveListToGroup</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>MoveListToGroupHandler</c> (local ADR 0085 §6, §7).</summary>
public static class MoveListToGroup
{
    /// <summary>Moves a list into a group, or out to the top level with null. It
    /// takes the last position among its new siblings, and may not take a name one
    /// of them already has.</summary>
    public sealed record Command(Guid ListId, Guid? GroupId);
}
