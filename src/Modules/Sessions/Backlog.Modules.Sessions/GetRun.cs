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
/// <c>get_run</c> of <c>delivery.surface.lifecycle@1</c>: one run in full, or null when the
/// worktree has no run by that id.
/// </summary>
public static class GetRun
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    public sealed record Query(string Worktree, string RunId);

    /// <summary>Reads the run through the surface's port.</summary>
    public sealed class Handler(IDeliverySurfaceLifecycle surface) : IQueryHandler<Query, RunPayload?>
    {
        public async Task<RunPayload?> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            var run = await surface.GetRunAsync(query.Worktree, query.RunId, cancellationToken).ConfigureAwait(false);

            return run is null ? null : Projections.Run(run);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Query"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, RunPayload?> handler)
    {
        public const string Name = "get_run";

        [McpServerTool(
            Name = Name,
            Title = "Read one run",
            ReadOnly = true,
            Idempotent = true,
            OpenWorld = false)]
        [Description(
            "One run of one worktree, with its stages in order, each with its last reported output. Answers with nothing when no run of that id is "
            + "recorded there — an absent run is an answer rather than a failure, which is how a caller checks before "
            + "reattaching. Read-only.")]
        public Task<RunPayload?> GetRunAsync(
            [Description("The full path of the worktree the run is recorded in.")]
            string worktree,
            [Description("The run id.")]
            string runId,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(worktree, runId), cancellationToken);
    }
}
