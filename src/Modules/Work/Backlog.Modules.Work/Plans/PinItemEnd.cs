using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Plans.Domain;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans;

/// <summary>The handler of the <c>PinItemEnd</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). The start stays; the end is the person's until it is handed back.</summary>
public sealed class PinItemEndHandler(PlanWrites writes)
    : ICommandHandler<PinItemEnd.Command, Result<PinItemEnd.Response>>
{
    public async Task<Result<PinItemEnd.Response>> Handle(PinItemEnd.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return await writes.ChangeAsync(plan => plan.PinEnd(command.ItemId, command.End), cancellationToken).ConfigureAwait(false) switch
        {
            Ok<RoadmapItem>(var item) => new PinItemEnd.Response(item.ToDto()),
            Failure failure => failure,
        };
    }
}
