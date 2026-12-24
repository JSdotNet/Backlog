namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>SkipKnowledgeEvent</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>SkipKnowledgeEventHandler</c> (local ADR 0085 §6, §7).</summary>
public static class SkipKnowledgeEvent
{
    /// <summary>Skips a Spotted, Considering or Going event, for <paramref name="Reason"/>: a
    /// Going event that is called off is skipped too.</summary>
    public sealed record Command(Guid Id, string Reason);
}
