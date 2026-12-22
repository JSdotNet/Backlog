using System.ComponentModel;
using System.Text.Json;

using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol;
using ModelContextProtocol.Server;

using static Backlog.Modules.Sessions.Mcp.SurfaceTools;

namespace Backlog.Modules.Sessions;

/// <summary>
/// <c>set_run_context</c> of <c>delivery.surface.lifecycle@1</c>: persists the gating state a
/// later phase reads back.
/// <para>
/// This is the operation that makes an approval survive a session: the engine's rule is that a
/// pull request is created only when the persisted approval says <c>approved</c>, and a
/// conversation's memory of an approval is not persistence.
/// </para>
/// </summary>
public static class SetRunContext
{
    /// <summary>The tool's arguments as a model sent them. <c>runContext</c> binds as a
    /// <see cref="JsonElement"/>, so a non-object reaches the handler and is refused by name.</summary>
    [OutsideUnitOfWork(SessionsMcpTools.ThroughTheStores)]
    public sealed record Command(
        string Worktree,
        string RunId,
        string? ChangeKind = null,
        string? Approval = null,
        string? ApprovalNote = null,
        string? Model = null,
        JsonElement? RunContext = null,
        string? SessionId = null);

    /// <summary>Writes the arguments supplied through the surface's port.</summary>
    public sealed class Handler(IDeliverySurfaceLifecycle surface) : ICommandHandler<Command>
    {
        public Task Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            var (worktree, runId, changeKind, approval, approvalNote, model, runContext, _) = command;

            return surface.SetRunContextAsync(
                worktree,
                runId,
                changeKind,
                approval,
                approvalNote,
                model,
                ObjectOrRefuse(runContext, nameof(runContext)),
                cancellationToken);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command> handler)
    {
        public const string Name = "set_run_context";

        [McpServerTool(
            Name = Name,
            Title = "Persist a run's gating state",
            ReadOnly = false,
            Idempotent = true,
            Destructive = false,
            OpenWorld = false)]
        [Description(
            "Persists the state a later phase reads back: the change kind that selects validation depth, the Personal "
            + "Validation decision and the wording behind it, the resolved model, and the run context — the resolved "
            + "phase map, tracker, policy, gates and where each came from. Every argument is optional and only the ones "
            + "supplied are written, so a later call recording an approval does not erase the change kind an earlier one "
            + "recorded. A later runContext replaces the top-level keys it names and keeps the rest.")]
        public Task SetRunContextAsync(
            [Description("The full path of the worktree the run is running in.")]
            string worktree,
            [Description("The run id start_run answered with.")]
            string runId,
            [Description("Optional. new-functionality, bug-fix, dependency-update or none.")]
            string? changeKind = null,
            [Description("Optional. The Personal Validation decision: pending, approved or rejected.")]
            string? approval = null,
            [Description("Optional. The user's own wording for that decision.")]
            string? approvalNote = null,
            [Description("Optional. The model resolved for the run.")]
            string? model = null,
            [Description("Optional. A JSON object: the run context, e.g. phases, tracker, policy, gates and origins. Kept verbatim; anything but an object is refused.")]
            JsonElement? runContext = null,
            [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(worktree, runId, changeKind, approval, approvalNote, model, runContext, sessionId), cancellationToken);
    }
}
