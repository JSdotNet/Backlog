using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Plans.Domain;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans;

/// <summary>The handler of the <c>PrioritiseItem</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). A linked backlog entry keeps its own priority.</summary>
public sealed class PrioritiseItemHandler(PlanWrites writes)
    : ICommandHandler<PrioritiseItem.Command, Result<PrioritiseItem.Response>>
{
    public async Task<Result<PrioritiseItem.Response>> Handle(PrioritiseItem.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return await writes.ChangeAsync(plan => plan.Prioritise(command.ItemId, command.Priority), cancellationToken).ConfigureAwait(false) switch
        {
            Ok<RoadmapItem>(var item) => new PrioritiseItem.Response(item.ToDto()),
            Failure failure => failure,
        };
    }
}
