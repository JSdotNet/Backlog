using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Mcp;

namespace Backlog.Modules.Work.Plans.Mcp;

/// <summary>
/// One repository's slice of the plan as <c>get_planned_work</c> and its old name <c>get_roadmap</c>
/// answer it: what is scheduled, the days it is read against, and where it disagrees with itself.
/// An item the import sized by its effort is answered with the window <see cref="RoadmapProjection"/>
/// gives it today, not the window last stored (local ADR 0096 §7; local ADR 0088 §4).
/// </summary>
internal static class PlannedWorkPayloads
{
    /// <summary>The slice of <paramref name="plan"/> filed under <paramref name="repository"/>.
    /// Refused, as the <see cref="ModelContextProtocol.McpException"/> a session reads, for a
    /// repository the directory does not know.</summary>
    /// <param name="rollups">The work each item gathered; with <paramref name="velocity"/>, what
    /// lays an effort-sized item out again. Optional: without either the stored windows answer.</param>
    /// <param name="clock">Where "today" comes from; <see cref="TimeProvider.System"/> when null.</param>
    internal static async Task<RoadmapPayload> SliceAsync(
        RoadmapPlanDto plan,
        string repository,
        IRepositoryDirectory repositories,
        IRoadmapItemRollup? rollups,
        IPlanningVelocity? velocity,
        TimeProvider? clock,
        CancellationToken cancellationToken)
    {
        var scope = RepositoryScope.Resolve(repositories, repository).ValueOrThrow();

        if (rollups is not null && velocity is not null)
        {
            // Only this repository's slice and what it waits on are gathered: gathering
            // walks the backlog, and a predecessor filed elsewhere still holds it back.
            var today = DateOnly.FromDateTime((clock ?? TimeProvider.System).GetLocalNow().DateTime);
            plan = await plan.WithDerivedWindowsAsync(
                rollups,
                velocity,
                today,
                item => Names(item.RepositoryAliases, scope.Alias),
                cancellationToken).ConfigureAwait(false);
        }

        // Aliases here, ids in the backlog tools, and the difference is not an
        // inconsistency to be smoothed over: the plan files work under the short
        // name a person types, the backlog files it under the coordinate.
        // TasksRepositoryRef carries both, which is why the mapping happens once
        // at the top.
        var items = plan.Items
            .Where(item => Names(item.RepositoryAliases, scope.Alias))
            .Select(Projections.RoadmapItem)
            .ToList();

        var milestones = plan.Milestones
            .Where(milestone => milestone.IsPlanWide || Names(milestone.RepositoryAliases, scope.Alias))
            .Select(Projections.Milestone)
            .ToList();

        // A contradiction names a pair of nodes, so it travels only when both
        // ends are in the slice being answered. One half of an arrow is not a
        // contradiction a reader can act on.
        var nodes = items.Select(item => item.Id)
            .Concat(milestones.Select(milestone => milestone.Id))
            .ToHashSet();

        var contradictions = plan.Contradictions
            .Where(contradiction => nodes.Contains(contradiction.NodeId) && nodes.Contains(contradiction.DependsOnId))
            .Select(Projections.Contradiction)
            .ToList();

        return new RoadmapPayload(scope.Id, scope.Alias, items, milestones, contradictions);
    }

    /// <summary>Whether a plan node is filed against this repository. A plan-wide
    /// milestone answers for every repository and is handled by its own clause;
    /// an empty list means unfiled, not "all".</summary>
    private static bool Names(IReadOnlyList<string> aliases, string alias) =>
        aliases.Contains(alias, StringComparer.OrdinalIgnoreCase);
}
