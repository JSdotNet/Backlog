using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.Modules.Work.UnitTests.Tasks.Mcp;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Goals.Mcp;
using Backlog.Modules.Work.Mcp;
using Backlog.Modules.Work.Plans.Mcp;
using Backlog.Modules.Work.Tasks.Mcp;
namespace Backlog.Modules.Work.UnitTests.Plans.Mcp;

/// <summary>
/// The plan, as the one read the port offers. Every other member throws, for the
/// reason <see cref="FakeTaskItems"/> gives.
/// </summary>
internal sealed class FakeRoadmapPlanning(RoadmapPlanDto plan) : IRoadmapPlanning
{
    // Nothing here writes, so there is never a change to announce.
    public event Action? Changed { add { } remove { } }

    public Task<RoadmapPlanDto> GetPlanAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(plan);
    }

    public Task<Result<RoadmapItemDto>> AddItemAsync(
        string title,
        DateOnly start,
        DateOnly end,
        PlanningPriority priority = PlanningPriority.Medium,
        IReadOnlyList<string>? repositoryAliases = null,
        string? lane = null,
        Guid? taskId = null,
        string? notes = null,
        string? tag = null,
        IReadOnlyList<string>? knowledgeRefs = null,
        CancellationToken cancellationToken = default) => throw Written(nameof(AddItemAsync));

    public Task<Result<RoadmapItemDto>> UpdateItemAsync(
        Guid itemId,
        string title,
        DateOnly start,
        DateOnly end,
        PlanningPriority priority,
        IReadOnlyList<string>? repositoryAliases = null,
        string? lane = null,
        Guid? taskId = null,
        string? notes = null,
        string? tag = null,
        IReadOnlyList<string>? knowledgeRefs = null,
        CancellationToken cancellationToken = default) => throw Written(nameof(UpdateItemAsync));

    public Task<Result<RoadmapItemDto>> RescheduleItemAsync(
        Guid itemId,
        DateOnly start,
        DateOnly end,
        string? lane = null,
        CancellationToken cancellationToken = default) => throw Written(nameof(RescheduleItemAsync));

    public Task<Result<RoadmapItemDto>> PinItemEndAsync(
        Guid itemId,
        DateOnly end,
        CancellationToken cancellationToken = default) => throw Written(nameof(PinItemEndAsync));

    public Task<Result<RoadmapItemDto>> UnpinItemEndAsync(
        Guid itemId,
        CancellationToken cancellationToken = default) => throw Written(nameof(UnpinItemEndAsync));

    public Task<Result<RoadmapItemDto>> CompleteItemAsync(
        Guid itemId,
        DateOnly on,
        CancellationToken cancellationToken = default) => throw Written(nameof(CompleteItemAsync));

    public Task<Result<IReadOnlyList<RoadmapItemDto>>> PutPlanOnMyDayAsync(
        string tag,
        DateOnly? on,
        CancellationToken cancellationToken = default) => throw Written(nameof(PutPlanOnMyDayAsync));

    public Task<Result<RoadmapItemDto>> ReopenItemAsync(
        Guid itemId,
        CancellationToken cancellationToken = default) => throw Written(nameof(ReopenItemAsync));

    public Task<Result<RoadmapItemDto>> PrioritiseItemAsync(
        Guid itemId,
        PlanningPriority priority,
        CancellationToken cancellationToken = default) => throw Written(nameof(PrioritiseItemAsync));

    public Task<Result> RemoveItemAsync(Guid itemId, CancellationToken cancellationToken = default) =>
        throw Written(nameof(RemoveItemAsync));

    public Task<Result<RoadmapMilestoneDto>> AddMilestoneAsync(
        string title,
        DateOnly on,
        MilestoneKind kind = MilestoneKind.Release,
        IReadOnlyList<string>? repositoryAliases = null,
        string? lane = null,
        bool isPlanWide = false,
        CancellationToken cancellationToken = default) => throw Written(nameof(AddMilestoneAsync));

    public Task<Result<RoadmapMilestoneDto>> UpdateMilestoneAsync(
        Guid milestoneId,
        string title,
        DateOnly on,
        MilestoneKind kind,
        IReadOnlyList<string>? repositoryAliases = null,
        string? lane = null,
        bool isPlanWide = false,
        CancellationToken cancellationToken = default) => throw Written(nameof(UpdateMilestoneAsync));

    public Task<Result> RemoveMilestoneAsync(Guid milestoneId, CancellationToken cancellationToken = default) =>
        throw Written(nameof(RemoveMilestoneAsync));

    public Task<Result> AddDependencyAsync(Guid nodeId, Guid dependsOnId, CancellationToken cancellationToken = default) =>
        throw Written(nameof(AddDependencyAsync));

    public Task<Result> RemoveDependencyAsync(Guid nodeId, Guid dependsOnId, CancellationToken cancellationToken = default) =>
        throw Written(nameof(RemoveDependencyAsync));

    public Task<Result<PlanImportResultDto>> ImportPlanItemsAsync(
        IReadOnlyList<PlanImportEntryDto> entries,
        IReadOnlyList<PlanTagEffortDto>? gatheredEffort = null,
        IReadOnlyList<PlanImportEntryDto>? createIfMissing = null,
        CancellationToken cancellationToken = default) =>
        throw Written(nameof(ImportPlanItemsAsync));

    public Task<IReadOnlyList<RoadmapItemScheduledDto>> KeepUpWithWorkAsync(
        DateOnly today,
        CancellationToken cancellationToken = default) =>
        throw Written(nameof(KeepUpWithWorkAsync));

    private static InvalidOperationException Written(string member) =>
        new($"A read-only MCP tool called IRoadmapPlanning.{member}.");
}
