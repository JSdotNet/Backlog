using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;

namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>The <c>CompleteItem</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>CompleteItemHandler</c> (local ADR 0085 §6, §7).</summary>
public static class CompleteItem
{
    /// <summary>
    /// Records the day an item's work was done, for work no task carries; completing a completed
    /// item moves the day. Gathered tasks outrank it wherever the plan is read
    /// (<see cref="RoadmapItemCompletion"/>), so a caller offers it only for an item that gathers
    /// none. The day is the caller's — today, as the person sees it — so the command stays a plain
    /// record of what was said; a day that has not come yet is refused.
    /// </summary>
    public sealed record Command(Guid ItemId, DateOnly On);

    /// <summary>The item as it stands once completed.</summary>
    public sealed record Response(RoadmapItemDto Item);
}
