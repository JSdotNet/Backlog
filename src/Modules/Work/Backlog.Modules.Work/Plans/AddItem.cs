using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Plans.Domain;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans;

/// <summary>The handler of the <c>AddItem</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). The plan refuses dates that make no window and a blank title.</summary>
public sealed class AddItemHandler(PlanWrites writes)
    : ICommandHandler<AddItem.Command, Result<AddItem.Response>>
{
    public async Task<Result<AddItem.Response>> Handle(AddItem.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return await writes.ChangeAsync(plan => plan.AddItem(command), cancellationToken).ConfigureAwait(false) switch
        {
            Ok<RoadmapItem>(var item) => new AddItem.Response(item.ToDto()),
            Failure failure => failure,
        };
    }
}
