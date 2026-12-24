using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;

namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>The <c>UnpinItemEnd</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>UnpinItemEndHandler</c> (local ADR 0085 §6, §7).</summary>
public static class UnpinItemEnd
{
    /// <summary>Lets the forecast decide where a started item ends again ("Use forecast").</summary>
    public sealed record Command(Guid ItemId);

    /// <summary>The item as it stands once handed back to the forecast.</summary>
    public sealed record Response(RoadmapItemDto Item);
}
