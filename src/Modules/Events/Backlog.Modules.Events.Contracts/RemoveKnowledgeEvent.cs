namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>RemoveKnowledgeEvent</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>RemoveKnowledgeEventHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RemoveKnowledgeEvent
{
    /// <summary>Removes an event added by mistake, from any state; afterwards neither
    /// <c>ListKnowledgeEvents</c> nor <c>GetKnowledgeEvent</c> answers it. Refused for an event holding
    /// its harvest task (<c>events.knowledge-event.removed-only-without-harvest-task</c>), and for an unknown or removed
    /// one (<c>knowledge_event.not_found</c>). Its tasks and notes stay where they are; the
    /// removal travels to the other devices like any other write.</summary>
    public sealed record Command(Guid Id);
}
