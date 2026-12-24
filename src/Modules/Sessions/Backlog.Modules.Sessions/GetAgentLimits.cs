using System.ComponentModel;

using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Sessions;

/// <summary>
/// <c>get_agent_limits</c>: Backlog's limits on the orchestrating agents (local ADR 0094 §18–§20)
/// for the herdr mods' grant (<c>herdr:mods</c>, local ADR 0093 §11) — the budget, today's spend,
/// the kill switch and the paused repositories.
/// </summary>
public static class GetAgentLimits
{
    /// <summary>The tool takes no arguments.</summary>
    public sealed record Query;

    /// <summary>Reads the limits as they stand.</summary>
    /// <param name="reader">The limits as they stand.</param>
    public sealed class Handler(IAgentLimitsReader reader) : IQueryHandler<Query, AgentLimitsPayload>
    {
        public async Task<AgentLimitsPayload> Handle(Query query, CancellationToken cancellationToken = default) =>
            AgentLimitsPayload.From(await reader.ReadAsync(cancellationToken).ConfigureAwait(false));
    }

    /// <summary>The MCP tool.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, AgentLimitsPayload> handler)
    {
        public const string Name = "get_agent_limits";

        [McpServerTool(Name = Name, Title = "Read the agents' budget, pauses and kill switch", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "Backlog's limits on the orchestrating agents: the daily token budget beside the uncached tokens today's "
            + "runs spent (UTC day, the figure list_run_usage reports), the per-item cap, whether the kill switch is on, "
            + "and the repositories paused after three failed sessions in a row. Read-only.")]
        public Task<AgentLimitsPayload> GetAgentLimitsAsync(CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(), cancellationToken);
    }
}
