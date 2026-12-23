using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Plans;
using Backlog.Modules.Work.Plans.Services;

namespace Backlog.Modules.Work.UnitTests.Plans;

/// <summary>
/// <see cref="IPlanReads"/> over a test's in-memory plan repository: the plan it holds, mapped as the
/// screens receive it. For a handler test whose plan lives in memory; the SQLite projection itself
/// is proved against the aggregate in <c>SqlitePlanReadsTests</c>.
/// </summary>
internal sealed class PlanReadsOver(IRoadmapPlanRepository plans) : IPlanReads
{
    public async Task<RoadmapPlanDto> ReadAsync(CancellationToken cancellationToken = default) =>
        (await plans.LoadAsync(cancellationToken)).ToDto();
}
