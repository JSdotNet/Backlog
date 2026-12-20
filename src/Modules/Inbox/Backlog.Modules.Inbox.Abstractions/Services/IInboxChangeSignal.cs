namespace Backlog.Modules.Inbox.Abstractions.Services;

/// <summary>
/// Says the Inbox was written on this machine by a writer outside the pane — the MCP tools, a recording's
/// write-back (local ADR 0095 §8) — so an open pane reloads. Work's <c>ITaskChangeSignal</c>, smaller: it carries no item,
/// and has no suppression scope, since neither the sync worker nor the pane's own writes raise it.
/// </summary>
public interface IInboxChangeSignal
{
    /// <summary>Raised after the Inbox was written outside the pane, on whatever
    /// thread wrote it.</summary>
    event Action? Changed;

    /// <summary>Tells the listeners the Inbox was written.</summary>
    void Raise();
}
