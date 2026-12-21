using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Plans.Domain;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans;

/// <summary>The handler of the <c>UnpinItemEnd</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). The forecast decides the end again.</summary>
public sealed class UnpinItemEndHandler(PlanWrites writes)
    : ICommandHandler<UnpinItemEnd.Command, Result<UnpinItemEnd.Response>>
{
    public async Task<Result<UnpinItemEnd.Response>> Handle(UnpinItemEnd.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return await writes.ChangeAsync(plan => plan.UnpinEnd(command.ItemId), cancellationToken).ConfigureAwait(false) switch
        {
            Ok<RoadmapItem>(var item) => new UnpinItemEnd.Response(item.ToDto()),
            Failure failure => failure,
        };
    }
}
