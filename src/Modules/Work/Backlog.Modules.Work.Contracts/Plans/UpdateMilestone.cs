using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;

namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>The <c>UpdateMilestone</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>UpdateMilestoneHandler</c> (local ADR 0085 §6, §7).</summary>
public static class UpdateMilestone
{
    /// <summary>Writes an edited milestone back: every field, in one go, for the same reason an
    /// item's edit does. Refused for an unknown milestone or a blank title.</summary>
    public sealed record Command(
        Guid MilestoneId,
        string Title,
        DateOnly On,
        MilestoneKind Kind,
        IReadOnlyList<string>? RepositoryAliases = null,
        string? Lane = null,
        bool IsPlanWide = false) : IMilestoneSpec;

    /// <summary>The milestone as it stands once edited.</summary>
    public sealed record Response(RoadmapMilestoneDto Milestone);
}
