using System.ComponentModel;
using System.Text.Json.Nodes;

using Backlog.Modules.Factory.Mcp;
using Backlog.Modules.Factory.Sequencing;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Factory;

/// <summary>
/// <c>list_held_gates</c>: the Personal Validation gates a repository's runs stand at that Backlog holds for its project manager first.
/// A thin door onto the sequencer: a refusal there reaches the caller with its code.
/// </summary>
/// <remarks>Rule: local ADR 0094 §25 and §26</remarks>
public static class ListHeldGates
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    public sealed record Query(string Repository);

    /// <summary>Answers the query as the tool publishes it, or throws the refusal the tool reports.</summary>
    public sealed class Handler(FactorySequencing sequencing) : IQueryHandler<Query, JsonObject>
    {
        public Task<JsonObject> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            return SequencerCalls.Guard(() => sequencing.ListHeldGatesAsync(query.Repository, cancellationToken));
        }
    }

    /// <summary>The MCP tool: hands its arguments to the handler as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, JsonObject> handler)
    {
        public const string Name = "list_held_gates";

        [McpServerTool(Name = Name, Title = "List the gates held for the project manager", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
        [Description(
            "The Personal Validation gates a repository's runs stand at that Backlog holds for its project manager first, for one "
            + "of its ticks, before routing them to the person: { repository, gates: [{ runId, gate, kind, entryId, "
            + "reachedAt, heldUntil, approval }] }. approval is the person's queue approval the run carries — what they "
            + "queued and when — or null, where only the person decides the gate. Read-only.")]
        public Task<JsonObject> ListHeldGatesAsync(
            [Description("The repository, as owner/name.")]
            string repository,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(repository), cancellationToken);
    }
}
