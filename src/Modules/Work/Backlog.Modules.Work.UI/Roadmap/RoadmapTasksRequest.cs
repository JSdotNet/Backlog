using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;

namespace Backlog.Modules.Work.UI.Roadmap;

/// <summary>A roadmap item's work — its plan tag and linked task — that the band asks the shell to show in the task list.</summary>
/// <remarks>Rule: .devbook/domain/work/domain.md#roadmap-item-gathering</remarks>
/// <param name="PlanTag">The plan tag with its <c>+</c>, the way a task carries it
/// (<c>.devbook/domain/work/features.plan.md#tagging-planned-work</c>).</param>
/// <param name="RepositoryAliases">The configured aliases behind the bar the request was
/// raised from, the first the anchor; empty for every repository. Never a scope on the
/// list, which would hide some of what the bar counted.</param>
/// <param name="LinkedTaskId">The task the item links, or null; a bare id.</param>
public sealed record RoadmapTasksRequest(string PlanTag, IReadOnlyList<string> RepositoryAliases, Guid? LinkedTaskId = null)
{
    /// <summary>
    /// The request for <paramref name="item"/>, opened from the bar <paramref name="barId"/>:
    /// a part's bar (<c>item@band</c>, with or without <c>#phase</c>) names that band's
    /// repository alone, a whole-item bar every configured repository the item names, and
    /// the no-repository band none. The linked task rides along from any bar.
    /// </summary>
    public static RoadmapTasksRequest For(
        RoadmapItemDto item,
        string? barId,
        IReadOnlyList<PlannedRepository> repositories)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(repositories);

        return new RoadmapTasksRequest(
            "+" + item.Tag,
            RoadmapPlanView.RepositoriesBehind(barId, item, repositories),
            item.TaskId);
    }
}
