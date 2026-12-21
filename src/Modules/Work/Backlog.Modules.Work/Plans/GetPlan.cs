using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans;

/// <summary>The handler of the <c>GetPlan</c> use case, whose request
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). It projects the stored
/// plan through the read port and loads no <see cref="Domain.RoadmapPlan"/>.</summary>
/// <param name="catchUp">Where the host replicates, the pull the first read waits for (local ADR
/// 0088 §4): a device that drew the plan it held before pulling could save over an edit the other PC
/// made. Optional — a host that does not replicate registers none — and bounded by whoever answers
/// it, so an offline device reads what it has.</param>
public sealed class GetPlanHandler(IPlanReads reads, IRoadmapCatchUp? catchUp = null)
    : IQueryHandler<GetPlan.Query, RoadmapPlanDto>
{
    public async Task<RoadmapPlanDto> Handle(GetPlan.Query query, CancellationToken cancellationToken = default)
    {
        if (catchUp is not null) await catchUp.CatchUpAsync(cancellationToken).ConfigureAwait(false);

        return await reads.ReadAsync(cancellationToken).ConfigureAwait(false);
    }
}
