using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Plans;

namespace Backlog.Modules.Work.UnitTests.Plans.Mcp;

/// <summary>The plan, as the one read the planned-work tools make. It counts its reads, so a test
/// can say a read went through it.</summary>
internal sealed class FakePlanReads(RoadmapPlanDto plan) : IPlanReads
{
    public int Reads { get; private set; }

    public Task<RoadmapPlanDto> ReadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Reads++;
        return Task.FromResult(plan);
    }
}
