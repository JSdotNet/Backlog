using System.ComponentModel;

using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Plans.Mcp;
using Backlog.Modules.Work.Tasks.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Plans;

/// <summary>
/// <c>get_roadmap</c>: the name <c>get_planned_work</c> had before Tasks and Roadmap Planning merged into Work (local ADR 0085 §4), still listed and answering exactly as <see cref="GetPlannedWork"/> does, so an agent or skill written against it keeps working.
/// </summary>
public static class GetRoadmap
{
    /// <param name="Repository">The repository in owner/name form.</param>
    public sealed record Query(string Repository);

    /// <summary>Reads the plan through the read port and answers the repository's slice
    /// (<see cref="PlannedWorkPayloads"/>). Refused, as the <c>McpException</c> a session reads, for
    /// a repository the directory does not know.</summary>
    /// <param name="catchUp">Where the host replicates, the pull the read waits for, as the plan's
    /// screens read it (local ADR 0088 §4).</param>
    /// <param name="rollups">The work each item gathered. Optional, as <paramref name="velocity"/> is:
    /// a head that composes the backlog without them answers the stored windows.</param>
    /// <param name="clock">Where "today" comes from; <see cref="TimeProvider.System"/> when null.</param>
    public sealed class Handler(
        IPlanReads reads,
        IRepositoryDirectory repositories,
        IRoadmapCatchUp? catchUp = null,
        IRoadmapItemRollup? rollups = null,
        IPlanningVelocity? velocity = null,
        TimeProvider? clock = null) : IQueryHandler<Query, RoadmapPayload>
    {
        public async Task<RoadmapPayload> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            if (catchUp is not null) await catchUp.CatchUpAsync(cancellationToken).ConfigureAwait(false);
            var plan = await reads.ReadAsync(cancellationToken).ConfigureAwait(false);

            return await PlannedWorkPayloads.SliceAsync(plan, query.Repository, repositories, rollups, velocity, clock, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Query"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, RoadmapPayload> handler)
    {
        public const string Name = "get_roadmap";

        [McpServerTool(Name = Name, Title = "Get the planned work for a repository (old name)", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description("The old name of get_planned_work, kept as an alias; prefer get_planned_work. The planned work, milestones and date contradictions belonging to one repository. Read-only.")]
        public Task<RoadmapPayload> GetRoadmapAsync(
            [Description("The repository in owner/name form, e.g. JSdotNet/Backlog.")]
            string repository,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(repository), cancellationToken);
    }
}
