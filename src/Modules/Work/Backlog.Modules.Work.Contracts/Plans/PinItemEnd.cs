using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;

namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>The <c>PinItemEnd</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>PinItemEndHandler</c> (local ADR 0085 §6, §7).</summary>
public static class PinItemEnd
{
    /// <summary>
    /// Fixes where an item ends, keeping its start: what a drag on the end of a started item's bar
    /// becomes. The start is work that began and cannot move, but the end is a forecast, and the
    /// person may know better; the pinned end is drawn instead of the forecast until
    /// <see cref="UnpinItemEnd"/>. The start is deliberately not part of the command.
    /// </summary>
    public sealed record Command(Guid ItemId, DateOnly End);

    /// <summary>The item as it stands once pinned.</summary>
    public sealed record Response(RoadmapItemDto Item);
}
