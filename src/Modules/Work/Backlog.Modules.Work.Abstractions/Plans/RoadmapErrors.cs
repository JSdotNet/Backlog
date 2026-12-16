
namespace Backlog.Modules.Work.Abstractions.Plans;

/// <summary>
/// The ways planning a roadmap is refused that no named rule covers: a missing title,
/// and an id the plan does not hold. Published, as the codes are part of the contract.
/// </summary>
/// <remarks>A refusal a named rule makes is coded by that rule's id instead (local ADR 0079).</remarks>
public static class RoadmapErrors
{
    public static Error TitleRequired() =>
        Error.Validation("roadmap.title_required", "Give the planned work a title.");

    public static Error ItemNotFound(Guid itemId) =>
        Error.NotFound("roadmap.item_not_found", $"There is no planned item {itemId} in this plan.");

    public static Error NodeNotFound(Guid nodeId) =>
        Error.NotFound(
            "roadmap.node_not_found",
            $"There is nothing in this plan with id {nodeId}, so nothing can depend on it.");
}
