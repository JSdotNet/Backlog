using System.ComponentModel;
using System.Text.Json.Nodes;

using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Mcp;
using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Factory.Shipping;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Factory;

/// <summary>
/// <c>complete_step</c> (<c>delivery.sequencer@1</c>): a step's outcome reported, its edge taken, and the next step answered.
/// A thin door onto the sequencer: a refusal there reaches the caller with its code.
/// </summary>
/// <remarks>Rule: local ADR 0094 §25 and §26</remarks>
public static class CompleteStep
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    [OutsideUnitOfWork(FactoryUseCases.AFileOfItsOwn)]
    public sealed record Command(string Step, string Outcome, string? RunId = null, string? Output = null, string? Kind = null, string? Repository = null, int? PullRequest = null, string? Head = null);

    /// <summary>Answers the command as the tool publishes it, or throws the refusal the tool reports.</summary>
    public sealed class Handler(FactorySequencing sequencing, ShipFlow shipping) : ICommandHandler<Command, JsonObject>
    {
        public Task<JsonObject> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            return SequencerCalls.Ship(command.Repository, command.PullRequest, command.Head) is { } brief
                ? SequencerCalls.Guard(() => shipping.CompleteStepAsync(brief.Repository, brief.PullRequest, brief.Head, command.Step, command.Outcome, command.Output, cancellationToken))
                : SequencerCalls.Guard(() => sequencing.CompleteStepAsync(SequencerCalls.RunId(command.RunId), command.Step, command.Outcome, command.Output, command.Kind, cancellationToken));
        }
    }

    /// <summary>The MCP tool: hands its arguments to the handler as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, JsonObject> handler)
    {
        public const string Name = "complete_step";

        [McpServerTool(Name = Name, Title = "Report a step's outcome and take its edge", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
        [Description(
            "Reports the outcome of the step the run stands at — one of its block's closed set, or blocked — and answers the "
            + "next step as next_step does, with skipped: every step passed over — { step, when } for a step its kind skips, "
            + "{ step, gate, condition } for a gate whose condition did not match. Backlog takes the edge: after Scope, into "
            + "the lane that claims the kind; a hand-back to an earlier step spends the step's budget, and once spent the "
            + "block's first outcome is taken instead; inside an open pair, either step of it may report. The first step moves "
            + "the entry to the configuration's entry.onStart. A gate's outcome must be the answer wait_gate or decide_gate "
            + "recorded.")]
        public Task<JsonObject> CompleteStepAsync(
            [Description("The step id next_step answered, e.g. update-base, scope, implement — or a ship block, e.g. fix-pr-checks.")]
            string step,
            [Description("The block's outcome, e.g. updated, scoped, built, clean, green, ready, approve; a ship block's, e.g. pushed, updated, merge-ready, spent.")]
            string outcome,
            [Description("The run id start_run answered with. Omit it for a ship block, which names its brief instead.")]
            string? runId = null,
            [Description("Optional. What the step did, as the stage's output says it; after a ship block's push, the new head.")]
            string? output = null,
            [Description("Optional, on scope. The kind Scope derived — a flow-code kind such as feature or defect, or a flow-spec folder. Omitted, the kind the run recorded with set_run_context is read.")]
            string? kind = null,
            [Description("A ship block's brief: the repository, as owner/name. With pullRequest and head, in place of runId.")]
            string? repository = null,
            [Description("A ship block's brief: the pull request's number.")]
            int? pullRequest = null,
            [Description("A ship block's brief: the head commit the event saw.")]
            string? head = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(step, outcome, runId, output, kind, repository, pullRequest, head), cancellationToken);
    }
}
