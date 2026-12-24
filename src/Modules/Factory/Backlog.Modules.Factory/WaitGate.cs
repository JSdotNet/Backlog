using System.ComponentModel;
using System.Text.Json.Nodes;

using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Mcp;
using Backlog.Modules.Factory.Sequencing;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Factory;

/// <summary>
/// <c>wait_gate</c> (<c>delivery.sequencer@1</c>): up to 50 seconds' wait for the answer of the gate a run stands at.
/// A thin door onto the sequencer: a refusal there reaches the caller with its code.
/// </summary>
/// <remarks>Rule: local ADR 0094 §25 and §26</remarks>
public static class WaitGate
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    [OutsideUnitOfWork(FactoryUseCases.AFileOfItsOwn)]
    public sealed record Command(string RunId, string Gate);

    /// <summary>Answers the command as the tool publishes it, or throws the refusal the tool reports.</summary>
    public sealed class Handler(FactorySequencing sequencing) : ICommandHandler<Command, JsonObject>
    {
        public Task<JsonObject> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            return SequencerCalls.Guard(() => sequencing.WaitGateAsync(command.RunId, command.Gate, cancellationToken));
        }
    }

    /// <summary>The MCP tool: hands its arguments to the handler as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, JsonObject> handler)
    {
        public const string Name = "wait_gate";

        [McpServerTool(Name = Name, Title = "Wait for a gate's answer", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
        [Description(
            "Waits up to 50 seconds for the gate the run stands at. A decision gate answers { decision, note, choice, "
            + "followUpEntryId, by }: decision approve, revise or decline — the Personal Validation question's Approve and "
            + "Approve + follow-up read approve, Revise revise, Reject decline — and by person, session or stand-in (with "
            + "provider and model). A project manager's answer at Personal Validation is by: stand-in with provider, model and "
            + "delegated: { to: \"project-manager\", queued, at } — what the person queued, entry or plan +tag, and when, in ISO "
            + "8601 with its offset; no other answer carries delegated. At an effective factory or dark level the reviewer and every merge check answer Personal "
            + "Validation unless a switch sends it to the person. A notification ask is answered by the person's reply to its "
            + "waiting question. A fact gate (dependencies, no-impediment, pr-checks, in-iteration) answers { cleared: true, "
            + "note } once its fact clears, or { parked: true, note } once its timeout ran out — then park the run: Backlog "
            + "asks the person and queues a session to resume it when the fact clears. { pending: true } means nothing "
            + "answered yet: call again. The pause gate answers { cleared: true } once the repository is no longer paused.")]
        public Task<JsonObject> WaitGateAsync(
            [Description("The run id start_run answered with.")]
            string runId,
            [Description("The gate's step id, as next_step answered it.")]
            string gate,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(runId, gate), cancellationToken);
    }
}
