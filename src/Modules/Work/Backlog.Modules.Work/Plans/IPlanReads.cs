using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;

namespace Backlog.Modules.Work.Plans;

/// <summary>
/// The read side of the plan, beside <see cref="IRoadmapPlanRepository"/>: it reads the stored plan
/// document straight into <see cref="RoadmapPlanDto"/>, so no Plans query loads a
/// <see cref="Domain.RoadmapPlan"/>. It writes nothing, begins no transaction of its own and tracks
/// nothing; a query handler takes this port and never the repository (local ADR 0085 §6).
/// </summary>
/// <remarks>
/// What the aggregate works out when it loads the document — an unreadable block skipped, a
/// repeated id kept once, a dependency on nothing dropped, a missing tag derived from the title,
/// the contradictions — is written out in the projection, and <c>SqlitePlanReadsTests</c> compares
/// it with the aggregate read from the same rows.
/// Decision: local ADR 0085 §6
/// </remarks>
public interface IPlanReads
{
    /// <summary>The whole plan, with its contradictions worked out, as
    /// <see cref="IRoadmapPlanRepository.LoadAsync"/> would answer it mapped; empty, never null, when
    /// nothing has been planned yet or the stored document does not read.</summary>
    Task<RoadmapPlanDto> ReadAsync(CancellationToken cancellationToken = default);
}
