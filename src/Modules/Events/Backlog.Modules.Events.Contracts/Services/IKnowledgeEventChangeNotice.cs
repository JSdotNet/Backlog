namespace Backlog.Modules.Events.Contracts.Services;

/// <summary>
/// The notice an open Events pane and the sync loop act on: raised once a command that saved an event or a
/// series commits — a pane edit, the To Event route, the Harvest Task Policy's filing, an applied attachment
/// request, an agent's <c>add_knowledge_event</c>. A refused command stored nothing and raises nothing, and a
/// copy taken from another device raises nothing. It carries nothing, and it may arrive on any thread.
/// </summary>
/// <remarks>Raised by the module alone, after the commit, from the aggregates' <c>KnowledgeEventChanged</c>
/// and <c>EventSeriesChanged</c> (local ADR 0086 §6), once per command; never by a store, a tool or another
/// context. One for the whole host, so a listener in one scope hears a write made through another.</remarks>
public interface IKnowledgeEventChangeNotice
{
    /// <summary>Raised after an event or a series was stored.</summary>
    event Action? Changed;
}
