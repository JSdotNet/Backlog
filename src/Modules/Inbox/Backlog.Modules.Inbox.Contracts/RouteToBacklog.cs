using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;

namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>RouteToBacklog</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>RouteToBacklogHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RouteToBacklog
{
    /// <summary>Turns an item into backlog entries — one per assigned repository, or one untargeted entry — and
    /// records where they went (.devbook/domain/inbox/features.md#route-to-tasks).
    /// <paramref name="EntryType"/> is one of <see cref="InboxEntryTypes.All"/>, case-insensitive, or null for a task.
    /// <paramref name="Schedule"/> is the due date and My Day given to every entry; null for neither.
    /// <paramref name="DoneNow"/> is Done now: one entry, made Done and ticked today (local ADR 0100).
    /// <paramref name="WaitingFor"/> is Waiting for: every entry made with who it waits on (local ADR 0100 §4).</summary>
    public sealed record Command(
        Guid Id,
        string? EntryType = null,
        InboxRouteScheduleDto? Schedule = null,
        bool DoneNow = false,
        InboxWaitingForDto? WaitingFor = null);
}
