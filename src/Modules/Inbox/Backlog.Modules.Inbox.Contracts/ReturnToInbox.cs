using Backlog.Modules.Inbox.Contracts.Services;

namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>ReturnToInbox</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>ReturnToInboxHandler</c> (local ADR 0085 §6, §7).</summary>
public static class ReturnToInbox
{
    /// <summary>
    /// Takes a route back: the item is unprocessed again and names no target. With <paramref name="DeleteTasks"/> — "Move to backlog", which made
    /// it went. With <paramref name="DeleteTasks"/> — "Move to backlog", which made
    /// the entries — those entries are deleted first; without it — "Link to task…",
    /// which made none — the task it named is left alone.
    /// <paramref name="MadeDone"/> is Done now's undo: its one entry was born Done
    /// and ticked, so Done does not count as started.
    /// </summary>
    public sealed record Command(Guid Id, bool DeleteTasks, bool MadeDone = false);
}
