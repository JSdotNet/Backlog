using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;

namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>The <c>GetPlan</c> use case's request, published so the screens and the other modules
/// send it to the <c>IQueryHandler</c> they inject; its handler is the module's
/// <c>GetPlanHandler</c> (local ADR 0085 §6, §7).</summary>
/// <remarks>It answers <see cref="RoadmapPlanDto"/>, the plan view the band, the Calendar, Insights and
/// the joins inside Work all read.</remarks>
public static class GetPlan
{
    /// <summary>The whole plan, with its contradictions worked out.</summary>
    public sealed record Query;
}
