using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;

namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>The <c>AddMilestone</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>AddMilestoneHandler</c> (local ADR 0085 §6, §7).</summary>
public static class AddMilestone
{
    /// <summary>Puts a fixed point on the plan — a release, a freeze, a review, a commitment. One
    /// day, no duration. Refused when it has no title.</summary>
    public sealed record Command(
        string Title,
        DateOnly On,
        MilestoneKind Kind = MilestoneKind.Release,
        IReadOnlyList<string>? RepositoryAliases = null,
        string? Lane = null,
        bool IsPlanWide = false) : IMilestoneSpec;

    /// <summary>The milestone as it was added.</summary>
    public sealed record Response(RoadmapMilestoneDto Milestone);
}
