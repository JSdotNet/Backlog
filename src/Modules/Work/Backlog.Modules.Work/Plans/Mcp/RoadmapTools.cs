using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.Modules.Work.Abstractions.Tasks.Services;

using ModelContextProtocol.Server;
using Backlog.Modules.Work.Mcp;
using Backlog.Modules.Work.Tasks.Mcp;

namespace Backlog.Modules.Work.Plans.Mcp;

/// <summary>
/// The plan above the backlog: what is scheduled, the days it is read against, and where it
/// disagrees with itself. An item the import sized by its effort is answered with the window
/// <see cref="RoadmapProjection"/> gives it today, not the window last stored (local ADR 0096
/// §7; local ADR 0088 §4).</summary>
/// <remarks>
/// Its own tool class: the SDK constructs the whole class per invocation, so one port per class
/// keeps a head that composes the backlog without the plan from failing <c>list_entries</c>.
/// The rollup and pace are optional for the same reason; without them the stored windows answer.</remarks>
/// <param name="clock">Where "today" comes from; <see cref="TimeProvider.System"/> when null.</param>
[McpServerToolType]
public sealed class RoadmapTools(
    IRoadmapPlanning planning,
    IRepositoryDirectory repositories,
    IRoadmapItemRollup? rollups = null,
    IPlanningVelocity? velocity = null,
    TimeProvider? clock = null)
{
    internal const string GetPlannedWork = "get_planned_work";

    /// <summary>The tool's name before Tasks and Roadmap Planning merged into Work (local
    /// ADR 0085 §4). Still registered, answering exactly as <see cref="GetPlannedWork"/>
    /// does, so an agent or skill written against it keeps working.</summary>
    internal const string GetRoadmap = "get_roadmap";

    [McpServerTool(Name = GetPlannedWork, Title = "Get the planned work for a repository", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("The planned work, milestones and date contradictions belonging to one repository. Read-only.")]
    public Task<RoadmapPayload> GetPlannedWorkAsync(
        [Description("The repository in owner/name form, e.g. JSdotNet/Backlog.")]
        string repository,
        CancellationToken cancellationToken = default) =>
        AnswerAsync(repository, cancellationToken);

    [McpServerTool(Name = GetRoadmap, Title = "Get the planned work for a repository (old name)", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("The old name of get_planned_work, kept as an alias; prefer get_planned_work. The planned work, milestones and date contradictions belonging to one repository. Read-only.")]
    public Task<RoadmapPayload> GetRoadmapAsync(
        [Description("The repository in owner/name form, e.g. JSdotNet/Backlog.")]
        string repository,
        CancellationToken cancellationToken = default) =>
        AnswerAsync(repository, cancellationToken);

    private async Task<RoadmapPayload> AnswerAsync(string repository, CancellationToken cancellationToken)
    {
        var scope = RepositoryScope.Resolve(repositories, repository).ValueOrThrow();

        var plan = await planning.GetPlanAsync(cancellationToken).ConfigureAwait(false);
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
