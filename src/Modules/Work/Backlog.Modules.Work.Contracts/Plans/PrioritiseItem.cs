using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;

namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>The <c>PrioritiseItem</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>PrioritiseItemHandler</c> (local ADR 0085 §6, §7).</summary>
public static class PrioritiseItem
{
    /// <summary>
    /// Changes how much the plan wants a piece of work. It touches the plan and nothing else: a
    /// linked backlog entry keeps its own priority, because the two are different judgements made
    /// for different reasons.
    /// </summary>
    public sealed record Command(Guid ItemId, PlanningPriority Priority);

    /// <summary>The item as it stands once prioritised.</summary>
    public sealed record Response(RoadmapItemDto Item);
}
