using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.Modules.Work.Plans.DomainModels;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans.Features.KeepUpWithWork;

/// <summary>
/// Lays every item the import sized by its effort out again from its unfinished work, and
/// stores each window that moved. Asked when the roadmap opens and when a task changes,
/// never on a pace change or a pulled plan, which only redraw (local ADR 0088 §4 and §5).
/// </summary>
/// <remarks>Rule: .devbook/domain/work/requirements.plan.md#requirement-a-plan-sized-by-its-effort-keeps-up-with-its-work</remarks>
/// <param name="Today">The day open work is placed from — the caller's, so what is stored
/// and what the caller draws are counted from the same day.</param>
public sealed record KeepUpWithWorkCommand(DateOnly Today);

/// <summary>
/// Projects the plan and writes only the windows that moved, through
/// <see cref="RoadmapPlan.PlaceByImport"/> so each stays effort-placed, and answers each
/// move in the <c>RoadmapItemScheduled</c> shape with the window it replaced. A run that
/// moves nothing saves nothing: an empty save still syncs (local ADR 0088 §4).
/// </summary>
/// <param name="catchUp">The pull the read waits for where the host replicates, so no window is stored over
/// a plan not yet pulled; awaited before <paramref name="gate"/>, so a slow pull holds up no other writer.</param>
/// <param name="gate">Held from the load to the save, as an import's or agent's plan write often follows the task write that started this run.</param>
public sealed class KeepUpWithWorkCommandHandler(
    IRoadmapPlanRepository plans,
    IPlanningVelocity velocity,
    IRoadmapItemRollup rollups,
    RoadmapPlanGate gate,
    IRoadmapCatchUp? catchUp = null) : ICommandHandler<KeepUpWithWorkCommand, IReadOnlyList<RoadmapItemScheduledDto>>
{
    public async Task<IReadOnlyList<RoadmapItemScheduledDto>> Handle(
        KeepUpWithWorkCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (catchUp is not null) await catchUp.CatchUpAsync(cancellationToken);

        using var held = await gate.EnterAsync(cancellationToken);
        var plan = await plans.LoadAsync(cancellationToken);
        var all = plan.ToDto();

        // Only an item the projection may move needs its work read: every other item
        // floors its successors by its stored end, which needs no gathering. A plan with
        // none reads neither the backlog nor the paces.
        List<RoadmapItemDto> keepingUp = [.. all.Items.Where(RoadmapProjection.KeepsUp)];
        if (keepingUp.Count == 0) return [];

        var gathered = await rollups.GatherPlanAsync(all with { Items = keepingUp }, cancellationToken);
        var paces = await velocity.ReadPacesInUseAsync(cancellationToken);

        var projected = RoadmapProjection.Project(all.Items, gathered, paces, command.Today, all.Milestones);

        var scheduled = new List<RoadmapItemScheduledDto>();
        foreach (var (stored, read) in all.Items.Zip(projected))
        {
            if (read.Start == stored.Start && read.End == stored.End) continue;

            var item = plan.Items.First(candidate => candidate.Id == stored.Id);
            var previous = item.Window;

            // Refused only for a window a person placed, which KeepsUp already left out.
            var placed = plan.PlaceByImport(item.Id, PlannedWindow.Of(read.Start, read.End), ImportPlacement.Effort);
            if (placed is not Ok<RoadmapItem>(var moved)) continue;

            scheduled.Add(moved.Scheduled(previous));
        }

        if (scheduled.Count > 0) await plans.SaveAsync(plan, cancellationToken);
        return scheduled;
    }
}
