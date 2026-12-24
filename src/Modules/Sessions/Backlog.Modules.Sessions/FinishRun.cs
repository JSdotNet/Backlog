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
/// <c>finish_run</c> of <c>delivery.surface.lifecycle@1</c>: closes a run with a final status and
/// a summary. A run only leaves <c>in_progress</c> through this call.
/// </summary>
public static class FinishRun
{
    /// <summary>The tool's arguments as a model sent them. <c>quality</c> binds as a
    /// <see cref="JsonElement"/>, so a non-object reaches the handler and is refused by name.</summary>
    [OutsideUnitOfWork(SessionsMcpTools.ThroughTheStores)]
    public sealed record Command(
        string Worktree,
        string RunId,
        string Status,
        string? Summary = null,
        IReadOnlyList<SyncUnitVerdictInput>? Verdicts = null,
        JsonElement? Quality = null,
        string? SessionId = null);

    /// <summary>Closes the run through the surface's port, its refusal relayed on the status.</summary>
    public sealed class Handler(IDeliverySurfaceLifecycle surface) : ICommandHandler<Command>
    {
        public async Task Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            var (worktree, runId, status, summary, verdicts, quality, _) = command;

            // Before the port, so a refused quality leaves the run open rather than
            // finished without it.
            var facts = ObjectOrRefuse(quality, nameof(quality));

            var finished = await surface
                .FinishRunAsync(worktree, runId, status, summary, Projections.Verdicts(verdicts), facts, cancellationToken)
                .ConfigureAwait(false);

            if (finished is Failure { Error: var refused }) throw Relayed(refused, nameof(status));
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command> handler)
    {
        public const string Name = "finish_run";

        [McpServerTool(
            Name = Name,
            Title = "Close a run",
            ReadOnly = false,
            Idempotent = true,
            Destructive = false,
            OpenWorld = false)]
        [Description(
            "Closes a run with its final status — done, blocked, parked or cancelled — and a summary of what it "
            + "delivered. A run only leaves in_progress through this call, so a flow that stops without it leaves a run "
            + "that later reads as abandoned rather than finished.")]
        public Task FinishRunAsync(
            [Description("The full path of the worktree the run is running in.")]
            string worktree,
            [Description("The run id start_run answered with.")]
            string runId,
            [Description("done, blocked, parked or cancelled.")]
            string status,
            [Description("Optional. What the run delivered.")]
            string? summary = null,
            [Description("Optional. A devbook sync sweep's verdicts: the units rows of its devbook-sync-report block, verbatim. Backlog keeps the latest verdict per chapter. Omit for a run that verified nothing.")]
            IReadOnlyList<SyncUnitVerdictInput>? verdicts = null,
            [Description("Optional. A JSON object: the run's Quality Facts as totals — reviewRounds { reportedBy, total, slices[{ slice, rounds }] }, blockers { reportedBy, rule { open, fixed }, bug { open, fixed }, rounds[{ slice, round, rule, bug }] } and escapedDefects { total, items[{ foundAt, summary }] }. Kept verbatim, replacing an earlier one; anything but an object is refused.")]
            JsonElement? quality = null,
            [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(worktree, runId, status, summary, verdicts, quality, sessionId), cancellationToken);
    }
}
