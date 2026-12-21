namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>AddKnowledgeEvent</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>AddKnowledgeEventHandler</c> (local ADR 0085 §6, §7).</summary>
public static class AddKnowledgeEvent
{
    /// <summary>Adds a Spotted event with <paramref name="Title"/> and, optionally, its series.
    /// Refused for a blank title (<c>events.knowledge-event.has-a-title</c>) and an unknown series.</summary>
    public sealed record Command(string Title, Guid? SeriesId = null);
}
