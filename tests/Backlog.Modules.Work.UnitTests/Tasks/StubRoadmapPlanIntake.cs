using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;

namespace Backlog.Modules.Work.UnitTests.Tasks;

/// <summary>A roadmap that lays nothing out: it counts its calls and gives the <see cref="Answer"/> it was told to.</summary>
internal sealed class StubRoadmapPlanIntake : IRoadmapPlanIntake
{
    public RoadmapIntakeResultDto Answer { get; set; } = RoadmapIntakeResultDto.Empty;

    public int Calls { get; private set; }

    public Task<RoadmapIntakeResultDto> LayOutAsync(RoadmapPlanIntakeRequestDto request, CancellationToken cancellationToken = default)
    {
        Calls++;
        return Task.FromResult(Answer);
    }
}
