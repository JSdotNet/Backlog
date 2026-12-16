using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Plans.DomainModels;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans.Features.RescheduleItem;

/// <summary>
/// Moves planned work in time, and to another lane when one is given: what a drag on the
/// timeline becomes, proposed by the view and decided here.
/// </summary>
/// <remarks>Rule: .devbook/domain/work/domain.plan.invariants.md#invariant-a-hand-move-hands-the-window-to-the-person</remarks>
/// <param name="Lane">The lane it lands in, or null to leave it filed where it is, so moving
/// something in time never silently refiles it.</param>
public sealed record RescheduleItemCommand(Guid ItemId, DateOnly Start, DateOnly End, string? Lane = null);

public sealed class RescheduleItemCommandHandler(IRoadmapPlanRepository plans, RoadmapPlanGate gate)
    : ICommandHandler<RescheduleItemCommand, Result<RoadmapItemDto>>
{
    public async Task<Result<RoadmapItemDto>> Handle(
        RescheduleItemCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var window = PlannedWindow.Create(command.Start, command.End);
        return window switch
        {
            Ok<PlannedWindow>(var planned) => await RescheduleAsync(planned),
            Failure failure => failure,
        };

        async Task<Result<RoadmapItemDto>> RescheduleAsync(PlannedWindow planned)
        {
            using var held = await gate.EnterAsync(cancellationToken);
            var plan = await plans.LoadAsync(cancellationToken);
            var lane = command.Lane is null ? null : PlanningLane.Of(command.Lane);
            var rescheduled = plan.Reschedule(command.ItemId, planned, lane);

            return rescheduled switch
            {
                Ok<RoadmapItem>(var item) => await SavedAsync(plan, item),
                Failure failure => failure,
            };
        }

        async Task<Result<RoadmapItemDto>> SavedAsync(RoadmapPlan plan, RoadmapItem item)
        {
            await plans.SaveAsync(plan, cancellationToken);
            return Result.Success(item.ToDto());
        }
    }
}
