using Backlog.Modules.Inbox.Contracts.Services;

namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>LinkToTask</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>LinkToTaskHandler</c> (local ADR 0085 §6, §7).</summary>
public static class LinkToTask
{
    /// <summary>Records that an item is already a task the backlog has — "Link to
    /// task…" — so it leaves the queue routed to that task and no new one is made.</summary>
    public sealed record Command(Guid Id, Guid TaskId);
}
