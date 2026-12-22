using System.ComponentModel;
using System.Security.Claims;
using System.Text.Json.Nodes;

using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Mcp;
using Backlog.Modules.Factory.Sequencing;
using Backlog.SharedKernel.Handlers;
using Backlog.SharedKernel.Mcp;

using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Backlog.Modules.Factory;

/// <summary>
/// <c>decide_gate</c> (<c>delivery.sequencer@1</c>): the person's answer given in chat recorded on a run's gate, or a project manager's decision under its grant.
/// A thin door onto the sequencer: a refusal there reaches the caller with its code.
/// </summary>
/// <remarks>Rule: local ADR 0094 §25 and §26</remarks>
public static class DecideGate
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    [OutsideUnitOfWork(FactoryUseCases.AFileOfItsOwn)]
    public sealed record Command(string RunId, string Gate, string Decision, string? Note, GateDecider Decider);

    /// <summary>Answers the command as the tool publishes it, or throws the refusal the tool reports.</summary>
    public sealed class Handler(FactorySequencing sequencing) : ICommandHandler<Command, JsonObject>
    {
        public Task<JsonObject> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            return SequencerCalls.Guard(() => sequencing.DecideGateAsync(command.RunId, command.Gate, command.Decision, command.Note, command.Decider, cancellationToken));
        }
    }

    /// <summary>The MCP tool: hands its arguments to the handler as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, JsonObject> handler)
    {
        public const string Name = "decide_gate";

        [McpServerTool(Name = Name, Title = "Record a gate answer given in chat", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
        [Description(
            "Records the person's answer given in the session's chat on the decision gate or notification ask the run "
            + "stands at, by: session, so the notification shows it decided; a fact gate takes no decision. The first "
            + "answer wins: a gate already answered keeps its answer, which this "
            + "returns. On the pause gate, approve is the person's Resume of a failures-in-a-row pause; a red target's pause "
            + "answers { held: true, note } until the target is green, and a project manager's decision on it is refused "
            + "(sequencer.pause_is_the_persons). Never record a reviewer's or your own judgement here — only the person's "
            + "words. Under a project "
            + "manager's grant it records the project manager's decision instead, delegated under the person's queue "
            + "approval and answered by: stand-in with provider, model and delegated: { to: \"project-manager\", queued, at }: "
            + "taken at Personal Validation alone and from an effective assisted up — an approval gate, a notification ask and "
            + "every gate at manual are refused (sequencer.gate_is_the_persons), pass them on to the person; accepted only for its own repository's run whose session came from an entry "
            + "or plan the person queued, and refused (sequencer.not_queued_work) for a fixer's or any other run; "
            + "and only while the gate is held for it — once that hold has ended the gate is the person's, and the "
            + "decision is refused (sequencer.hold_ended): pass the gate on to the person instead. A project manager "
            + "approves only with every check Backlog can know passing; otherwise approve is refused, saying to pass the "
            + "gate on to the person: its own session worked on the run (sequencer.judge_not_independent), "
            + "the run's own checks or its pull request's not green (sequencer.checks_not_green), "
            + "a protected path touched (sequencer.protected_path), a decision record or devbook chapter other than a "
            + "requirement or invariant touched (sequencer.decision_record), the day's token budget or the entry's cap spent (sequencer.limit_reached), "
            + "or one of these unreadable (sequencer.unread_fact). Pull request checks still running, or no pull "
            + "request open yet, refuse it as sequencer.checks_pending: try again within the hold, and pass the gate on "
            + "to the person once it ends. Revise and decline are never refused for them. A decision whose judge stays "
            + "unknown — provider or model neither named nor read from the project manager's session — is refused "
            + "(sequencer.judge_unknown).")]
        public Task<JsonObject> DecideGateAsync(
            [Description("The run id start_run answered with.")]
            string runId,
            [Description("The gate's step id, as next_step answered it.")]
            string gate,
            [Description("approve, revise or decline.")]
            string decision,
            [Description("Optional. The person's words; a project manager's, the line of the entry, plan or chapter that settled it.")]
            string? note = null,
            [Description("Optional, a project manager's. The provider that judged the decision, recorded with it; omitted, the project manager's own session's.")]
            string? provider = null,
            [Description("Optional, a project manager's. The model that judged the decision, recorded with it; omitted, the project manager's own session's.")]
            string? model = null,
            RequestContext<CallToolRequestParams>? request = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(runId, gate, decision, note, DeciderOf(request?.User, provider, model)), cancellationToken);

        /// <summary>Who calls <c>decide_gate</c>: the project manager of the repository its grant is
        /// bound to (local ADR 0094 §16), or the session recording the person's words.</summary>
        internal static GateDecider DeciderOf(ClaimsPrincipal? user) => DeciderOf(user, null, null);

        /// <summary>Who calls <c>decide_gate</c>, with the provider and model that judged a project
        /// manager's decision; the session's records the person's words, which no model judged.</summary>
        internal static GateDecider DeciderOf(ClaimsPrincipal? user, string? provider, string? model) =>
            McpGrantClaims.BoundRepositoryOf(user) is { } repository ? GateDecider.ProjectManager(repository, provider, model) : GateDecider.Session;
    }
}
