using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;

namespace Backlog.Modules.Work.Abstractions.Tasks.Services;

/// <summary>
/// Where Import hands the <c>plan</c> entries of a document once its task entries are
/// down (local ADR 0096).
/// <para>
/// A port on the task side, as <see cref="IRoadmapTagSource"/> is the other way; an adapter that
/// sees both sides calls the plan side's import command. A command, not an event: pressing
/// Import changes the plan.
/// </para>
/// </summary>
public interface IRoadmapPlanIntake
{
    /// <summary>
    /// Lays the request out on the roadmap. A refusal — a circular <c>after:</c> —
    /// comes back as <see cref="RoadmapIntakeResultDto.Refusal"/> rather than a
    /// failure: the tasks were written first and stay written, so the caller reports
    /// it beside them instead of failing the whole import.
    /// </summary>
    Task<RoadmapIntakeResultDto> LayOutAsync(
        RoadmapPlanIntakeRequestDto request,
        CancellationToken cancellationToken = default);
}
