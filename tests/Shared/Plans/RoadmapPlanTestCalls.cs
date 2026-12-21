using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Plans.Domain;

namespace Backlog.Tests;

/// <summary>
/// The plan's behaviours as a test calls them with the plan's own value objects: each builds the
/// published request the behaviour takes as its spec (local ADR 0085 §12) and calls it, so a test
/// that arranges a plan reads as the plan's steps. It decides nothing the plan does not.
/// </summary>
internal static class RoadmapPlanTestCalls
{
    public static Result<RoadmapItem> AddItem(
        this RoadmapPlan plan,
        string title,
        PlannedWindow window,
        PlanningPriority priority = PlanningPriority.Medium,
        RepositoryScope? scope = null,
        PlanningLane? lane = null,
        Guid? taskId = null,
        string? notes = null,
        PlanningTag? tag = null,
        KnowledgeReferences? knowledgeRefs = null) =>
        plan.AddItem(new AddItem.Command(title, window.Start, window.End, priority, scope?.Aliases, LaneOf(lane), taskId, notes, tag?.Value, knowledgeRefs?.Refs));

    public static Result<RoadmapItem> UpdateItem(
        this RoadmapPlan plan,
        Guid itemId,
        string title,
        PlannedWindow window,
        PlanningPriority priority,
        RepositoryScope? scope = null,
        PlanningLane? lane = null,
        Guid? taskId = null,
        string? notes = null,
        PlanningTag? tag = null,
        KnowledgeReferences? knowledgeRefs = null) =>
        plan.UpdateItem(itemId, new UpdateItem.Command(itemId, title, window.Start, window.End, priority, scope?.Aliases, LaneOf(lane), taskId, notes, tag?.Value, knowledgeRefs?.Refs));

    public static Result<RoadmapItem> Reschedule(this RoadmapPlan plan, Guid itemId, PlannedWindow window, PlanningLane? lane = null) =>
        plan.Reschedule(itemId, new RescheduleItem.Command(itemId, window.Start, window.End, lane?.Name));

    public static Result<IReadOnlyList<RoadmapItem>> PutPlanOnMyDay(this RoadmapPlan plan, PlanningTag tag, DateOnly? on) =>
        plan.PutPlanOnMyDay(new PutPlanOnMyDay.Command(tag.Value, on));

    public static Result<Milestone> AddMilestone(
        this RoadmapPlan plan,
        string title,
        DateOnly on,
        MilestoneKind kind = MilestoneKind.Release,
        RepositoryScope? scope = null,
        PlanningLane? lane = null,
        bool isPlanWide = false) =>
        plan.AddMilestone(new AddMilestone.Command(title, on, kind, scope?.Aliases, LaneOf(lane), isPlanWide));

    public static Result<Milestone> UpdateMilestone(
        this RoadmapPlan plan,
        Guid milestoneId,
        string title,
        DateOnly on,
        MilestoneKind kind,
        RepositoryScope? scope = null,
        PlanningLane? lane = null,
        bool isPlanWide = false) =>
        plan.UpdateMilestone(milestoneId, new UpdateMilestone.Command(milestoneId, title, on, kind, scope?.Aliases, LaneOf(lane), isPlanWide));

    // The default lane is no lane on the wire.
    private static string? LaneOf(PlanningLane? lane) => lane is null || lane.IsDefault ? null : lane.Name;
}
