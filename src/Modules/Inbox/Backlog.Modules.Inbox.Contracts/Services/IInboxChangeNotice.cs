namespace Backlog.Modules.Inbox.Contracts.Services;

/// <summary>
/// The notice an open Inbox reads again on: raised once a command that changed an item commits — a
/// capture or an archive over MCP, a note the Brain filed, a decision the pane took, a capture or a
/// note the sync took in. A refused command stored nothing and raises nothing. It carries nothing,
/// and it may arrive on any thread.
/// </summary>
/// <remarks>Raised by the module alone, after the commit, from the item's <c>InboxItemChanged</c>
/// (local ADR 0085 §8, local ADR 0086 §6); never by a store, a tool or another context. One for the
/// whole host, so a listener in one scope hears a write made through another.</remarks>
public interface IInboxChangeNotice
{
    /// <summary>Raised after an item was stored.</summary>
    event Action? Changed;
}
