namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>RenameKnowledgeEvent</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>RenameKnowledgeEventHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RenameKnowledgeEvent
{
    /// <summary>Renames the event; refused for a blank title (<c>events.knowledge-event.has-a-title</c>).</summary>
    public sealed record Command(Guid Id, string Title);
}
