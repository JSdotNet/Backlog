using System.ComponentModel;
using System.Text.Json;

using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

using static Backlog.Modules.Sessions.Mcp.SurfaceTools;

namespace Backlog.Modules.Sessions;

/// <summary>
/// <c>list_runs</c> of <c>delivery.surface.lifecycle@1</c>: every run this machine has recorded
/// for one worktree.
/// </summary>
public static class ListRuns
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    public sealed record Query(string Worktree);

    /// <summary>Reads the worktree's runs through the surface's port.</summary>
    public sealed class Handler(IDeliverySurfaceLifecycle surface) : IQueryHandler<Query, RunsPayload>
    {
        public async Task<RunsPayload> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            var runs = await surface.ListRunsAsync(query.Worktree, cancellationToken).ConfigureAwait(false);

            return Projections.Runs(query.Worktree, runs);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Query"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, RunsPayload> handler)
    {
        public const string Name = "list_runs";

        [McpServerTool(
            Name = Name,
            Title = "List the runs of a worktree",
            ReadOnly = true,
            Idempotent = true,
            OpenWorld = false)]
        [Description(
            "The runs recorded for one worktree, newest first — the ones this application recorded and the ones it "
            + "imported from a dashboard, which read alike, each stage with its last reported output. Read-only.")]
        public Task<RunsPayload> ListRunsAsync(
            [Description("The full path of the worktree to list runs for.")]
            string worktree,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(worktree), cancellationToken);
    }
}
