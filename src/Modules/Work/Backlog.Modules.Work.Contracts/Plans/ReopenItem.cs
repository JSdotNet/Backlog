using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;

namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>The <c>ReopenItem</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>ReopenItemHandler</c> (local ADR 0085 §6, §7).</summary>
public static class ReopenItem
{
    /// <summary>Opens an item a person completed by hand again ("Reopen"). Refused for an unknown item.</summary>
    public sealed record Command(Guid ItemId);

    /// <summary>The item as it stands once reopened.</summary>
    public sealed record Response(RoadmapItemDto Item);
}
