using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;

namespace Backlog.Modules.Work.Abstractions.Plans.Services;

/// <summary>
/// The plans the backlog holds because somebody imported them, one per distinct
/// <c>import_plan_id</c> and written with the plan sigil, and what their tasks registered:
/// what the shelf of plans not yet on the roadmap is built from.
/// </summary>
/// <remarks>
/// A port on Work's published surface, as <see cref="IRoadmapItemRollup"/> is, because the band
/// asks only its own module's surface. Rule: .devbook/domain/work/features.plan.md#laying-out-a-plan-whose-tasks-arrived-first (local ADR 0013 §3)
/// </remarks>
public interface IImportedPlanSource
{
    /// <summary>Every imported plan in the backlog, in the order its first task
    /// appears there.</summary>
    Task<IReadOnlyList<ImportedPlanDto>> ListAsync(CancellationToken cancellationToken = default);
}
