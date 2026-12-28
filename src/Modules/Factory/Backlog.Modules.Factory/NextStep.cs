using System.ComponentModel;
using System.Text.Json.Nodes;

using Backlog.Modules.Factory.Mcp;
using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Factory.Shipping;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Factory;

/// <summary>
/// <c>next_step</c> (<c>delivery.sequencer@1</c>): the step a run stands at, or a ship block's, read again safely.
/// A thin door onto the sequencer: a refusal there reaches the caller with its code.
/// </summary>
/// <remarks>Rule: local ADR 0094 §25 and §26</remarks>
public static class NextStep
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    public sealed record Query(string? RunId = null, string? Repository = null, int? PullRequest = null, string? Head = null);

    /// <summary>Answers the query as the tool publishes it, or throws the refusal the tool reports.</summary>
    public sealed class Handler(FactorySequencing sequencing, ShipFlow shipping) : IQueryHandler<Query, JsonObject>
    {
        public Task<JsonObject> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            return SequencerCalls.Ship(query.Repository, query.PullRequest, query.Head) is { } brief
                ? SequencerCalls.Guard(() => shipping.NextStepAsync(brief.Repository, brief.PullRequest, brief.Head, cancellationToken))
                : SequencerCalls.Guard(() => sequencing.NextStepAsync(SequencerCalls.RunId(query.RunId), cancellationToken));
        }
    }

    /// <summary>The MCP tool: hands its arguments to the handler as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, JsonObject> handler)
    {
        public const string Name = "next_step";

        [McpServerTool(Name = Name, Title = "Read the step a run stands at", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
        [Description(
            "The step the run stands at: { step, phase, stageIndex, budgetLeft, fields }, with continues naming the step whose session it runs in, a pair { together: [previous, step], "
            + "mode, stageIndexes } — mode together or sliced — { gate: { id, kind, … } }, or { done: true }, with the run's "
            + "pinned configuration, version (the commit), lane, target branch and level. While the repository is paused it is "
            + "{ gate: { id: \"pause\", kind: \"pause\", cause, reason } }: wait_gate on pause until it clears, then call "
            + "next_step again. Safe to repeat: a resumed run finds its place this way.")]
        public Task<JsonObject> NextStepAsync(
            [Description("The run id start_run answered with. Omit it for a ship block, which names its brief instead.")]
            string? runId = null,
            [Description("A ship block's brief: the repository, as owner/name. With pullRequest and head, in place of runId.")]
            string? repository = null,
            [Description("A ship block's brief: the pull request's number.")]
            int? pullRequest = null,
            [Description("A ship block's brief: the head commit the event saw.")]
            string? head = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(runId, repository, pullRequest, head), cancellationToken);
    }
}
