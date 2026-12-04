
namespace Backlog.Modules.Work.Abstractions.Plans;

/// <summary>
/// Every way planning a roadmap can be refused, named once.
/// <para>
/// Published rather than internal because the codes are part of the contract: a
/// screen that wants to say "that would make the plan circular" in its own words,
/// or to keep a dialog open only for a validation failure, has to be able to
/// match on something more stable than a message string.
/// </para>
/// <para>
/// A refusal a named rule makes is coded by that rule's id instead (local ADR 0079): the
/// plan's in <c>RoadmapPlanRules</c>, the window's on <c>PlannedWindow</c>, and the
/// completion day's on <c>CompleteItemCommandHandler</c>. What stays here is what no
/// invariant names: a missing title, and an id the plan does not hold.
/// </para>
/// </summary>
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
