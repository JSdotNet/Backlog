using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Plans.Domain;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans;

/// <summary>The handler of the <c>RescheduleItem</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). The window becomes the person's (<see cref="RoadmapPlan.Reschedule"/>).</summary>
public sealed class RescheduleItemHandler(PlanWrites writes)
    : ICommandHandler<RescheduleItem.Command, Result<RescheduleItem.Response>>
{
    public async Task<Result<RescheduleItem.Response>> Handle(RescheduleItem.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return await writes.ChangeAsync(plan => plan.Reschedule(command.ItemId, command), cancellationToken).ConfigureAwait(false) switch
        {
            Ok<RoadmapItem>(var item) => new RescheduleItem.Response(item.ToDto()),
            Failure failure => failure,
        };
    }
}
