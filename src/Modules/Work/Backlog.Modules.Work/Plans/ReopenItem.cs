using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Plans.Domain;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans;

/// <summary>The handler of the <c>ReopenItem</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). An open item stays open.</summary>
public sealed class ReopenItemHandler(PlanWrites writes)
    : ICommandHandler<ReopenItem.Command, Result<ReopenItem.Response>>
{
    public async Task<Result<ReopenItem.Response>> Handle(ReopenItem.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return await writes.ChangeAsync(plan => plan.ReopenItem(command.ItemId), cancellationToken).ConfigureAwait(false) switch
        {
            Ok<RoadmapItem>(var item) => new ReopenItem.Response(item.ToDto()),
            Failure failure => failure,
        };
    }
}
