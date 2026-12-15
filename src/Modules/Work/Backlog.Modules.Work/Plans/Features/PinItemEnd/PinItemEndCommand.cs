using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Plans.DomainModels;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans.Features.PinItemEnd;

/// <summary>
/// Fixes where an item ends, so the forecast no longer decides it.
/// <para>
/// This is what a drag on the end of a started item's bar becomes: the start is work
/// that began and cannot move, but the end is a prediction, and the person may know
/// better. The start is deliberately not part of the command.
/// </para>
/// </summary>
public sealed record PinItemEndCommand(Guid ItemId, DateOnly End);

public sealed class PinItemEndCommandHandler(IRoadmapPlanRepository plans, RoadmapPlanGate gate)
    : ICommandHandler<PinItemEndCommand, Result<RoadmapItemDto>>
{
    public async Task<Result<RoadmapItemDto>> Handle(
        PinItemEndCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        using var held = await gate.EnterAsync(cancellationToken);
        var plan = await plans.LoadAsync(cancellationToken);
        var pinned = plan.PinEnd(command.ItemId, command.End);
        return pinned switch
        {
            Ok<RoadmapItem>(var item) => await SavedAsync(item),
            Error error => error,
            Failure failure => failure,
        };

        async Task<Result<RoadmapItemDto>> SavedAsync(RoadmapItem item)
        {
            await plans.SaveAsync(plan, cancellationToken);
            return Result.Success(item.ToDto());
        }
    }
}
