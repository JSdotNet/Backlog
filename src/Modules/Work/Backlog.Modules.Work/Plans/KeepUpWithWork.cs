using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Plans.Domain;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans;

/// <summary>
/// The handler of the <c>KeepUpWithWork</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). It projects the plan and
/// writes only the windows that moved, through <see cref="RoadmapPlan.PlaceByImport"/> so each stays
/// effort-placed, and answers each move in the <c>RoadmapItemScheduled</c> shape with the window it
/// replaced. A run that moves nothing saves nothing and raises no <see cref="PlanChanged"/>: an empty
/// save still syncs (local ADR 0088 §4).
/// </summary>
/// <remarks>Rule: .devbook/domain/work/requirements.plan.md#requirement-a-plan-sized-by-its-effort-keeps-up-with-its-work</remarks>
/// <param name="catchUp">The pull the read waits for where the host replicates, so no window is stored over
/// a plan not yet pulled; awaited before the plan's gate, so a slow pull holds up no other writer.</param>
/// <param name="writes">Holds the gate from the load to the save, as an import's or agent's plan write often
/// follows the task write that started this run.</param>
public sealed class KeepUpWithWorkHandler(
    PlanWrites writes,
    IPlanningVelocity velocity,
    IRoadmapItemRollup rollups,
    IRoadmapCatchUp? catchUp = null) : ICommandHandler<KeepUpWithWork.Command, KeepUpWithWork.Response>
{
    public async Task<KeepUpWithWork.Response> Handle(KeepUpWithWork.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (catchUp is not null) await catchUp.CatchUpAsync(cancellationToken).ConfigureAwait(false);

        using var held = await writes.EnterAsync(cancellationToken).ConfigureAwait(false);
        var plan = await writes.LoadAsync(cancellationToken).ConfigureAwait(false);
        var all = plan.ToDto();

        // Only an item the projection may move needs its work read: every other item
        // floors its successors by its stored end, which needs no gathering. A plan with
        // none reads neither the backlog nor the paces.
        List<RoadmapItemDto> keepingUp = [.. all.Items.Where(RoadmapProjection.KeepsUp)];
        if (keepingUp.Count == 0) return new KeepUpWithWork.Response([]);

        var gathered = await rollups.GatherPlanAsync(all with { Items = keepingUp }, cancellationToken).ConfigureAwait(false);
        var paces = await velocity.ReadPacesInUseAsync(cancellationToken).ConfigureAwait(false);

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

        if (scheduled.Count > 0) await writes.SaveAsync(plan, cancellationToken).ConfigureAwait(false);
        return new KeepUpWithWork.Response(scheduled);
    }
}
