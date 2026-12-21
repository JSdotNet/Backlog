namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>GetKnowledgeEvent</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>GetKnowledgeEventHandler</c> (local ADR 0085 §6, §7).</summary>
public static class GetKnowledgeEvent
{
    /// <summary>One event as the editor reads it; <c>knowledge_event.not_found</c> when none has
    /// that id.</summary>
    public sealed record Query(Guid Id);
}
