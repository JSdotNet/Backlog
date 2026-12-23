using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Plans.Domain;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans;

/// <summary>The handler of the <c>UpdateItem</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). Every field is applied at once, so a refused one leaves the item unedited.</summary>
public sealed class UpdateItemHandler(PlanWrites writes)
    : ICommandHandler<UpdateItem.Command, Result<UpdateItem.Response>>
{
    public async Task<Result<UpdateItem.Response>> Handle(UpdateItem.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return await writes.ChangeAsync(plan => plan.UpdateItem(command.ItemId, command), cancellationToken).ConfigureAwait(false) switch
        {
            Ok<RoadmapItem>(var item) => new UpdateItem.Response(item.ToDto()),
            Failure failure => failure,
        };
    }
}
