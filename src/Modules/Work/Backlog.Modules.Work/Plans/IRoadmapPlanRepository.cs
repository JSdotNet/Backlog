using Backlog.Modules.Work.Plans.DomainModels;

namespace Backlog.Modules.Work.Plans;

/// <summary>
/// Local-first persistence for the <see cref="RoadmapPlan"/> aggregate.
/// Whole-plan load and save only: a save lands completely or leaves the previous plan intact.
/// <para>
/// Not registered by <c>AddRoadmapModule()</c>: which adapter implements it is the host's decision.
/// </para>
/// </summary>
/// <remarks>Term: .devbook/domain/work/domain.plan.md#plan</remarks>
public interface IRoadmapPlanRepository
{
    /// <summary>The stored plan, or an empty one when nothing has been planned
    /// yet. Never null: a first run is not a failure.</summary>
    Task<RoadmapPlan> LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>Writes the whole plan. Must be atomic from a reader's point of
    /// view — a half-written plan is worse than an out-of-date one.</summary>
    Task SaveAsync(RoadmapPlan plan, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the whole plan at the stamp the stored plan already carries, so the write
    /// is not a newer version of the replicated document (local ADR 0088 §4). With nothing
    /// stored, or in a repository that keeps no stamp, it saves as <see cref="SaveAsync"/> does.
    /// </summary>
    /// <remarks>Decision: local ADR 0060 §3</remarks>
    Task SaveKeepingStampAsync(RoadmapPlan plan, CancellationToken cancellationToken = default) =>
        SaveAsync(plan, cancellationToken);
}
