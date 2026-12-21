namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>ListKnowledgeEvents</c> use case's request and answer, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>ListKnowledgeEventsHandler</c> (local ADR 0085 §6, §7).</summary>
public static class ListKnowledgeEvents
{
    /// <summary>Every event, by date and whatever its state, in two sections: Upcoming, the
    /// events not over yet (ending, or else starting, today or later on the desktop clock, so one
    /// still running today counts), soonest start first, then the undated ones; then Past, the
    /// rest, most recent first: the latest last day first, then the latest start. An empty section is left out. Each upcoming event with a map point
    /// that is not Skipped carries its map number, 1..n in that order.</summary>
    public sealed record Query();

    /// <summary>The sections, in the order the list draws them.</summary>
    public sealed record Response(IReadOnlyList<KnowledgeEventSectionDto> Sections);
}
