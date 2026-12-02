using Backlog.SharedKernel.Mcp;

namespace Backlog.Infrastructure.Mcp;

/// <summary>
/// The channel's own tools: the agent grants and the requests for them (local ADR 0058 §5),
/// and <c>open_window</c> (local ADR 0043 §7). The agent grants and scopes belong to the MCP
/// channel, not to a context (local ADR 0073 §6), so these are the groups this project keeps
/// while every context's group ships from that context's adapters (local ADR 0074 §2).
/// <see cref="McpToolCatalog"/> always includes them.
/// </summary>
public static class ChannelMcpTools
{
    /// <summary>
    /// <c>open_window</c>, which shows the person a registered surface in a window or as a web
    /// link (local ADR 0043 §7), behind no key.
    /// <para>
    /// <b>Ungated on purpose.</b> ADR 0043 §7 gives pop-out, its routes and this tool no
    /// feature flag: the tool adds no surface and removes none. What a flag hides is the
    /// surface, and the catalog the tool reads leaves out a surface whose own flag is off — so
    /// a switched-off surface is out of reach here too, as a refusal naming the surfaces that
    /// remain.
    /// </para>
    /// </summary>
    public static McpToolGroup Windows { get; } = new(
        FeatureKey: null,
        typeof(WindowTools),
        [WindowTools.OpenWindow]);

    /// <summary>The notice an agent grant write names: the settings page's Agents card and the
    /// agent request window.</summary>
    public const string AgentChanges =
        "IMcpGrantStore.Changed and IMcpAccessRequestStore.Changed, which McpAccessDesk.Changed relays: the MCP server settings page's Agents card and the agent request window";

    /// <summary>The channel's groups, scopes and notices.</summary>
    public static McpToolSet Tools { get; } = new(
        [Windows, AccessTools.Group, GrantTools.Group],
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [WindowTools.OpenWindow] = McpScopes.UiOpen,

            // The granting tools, whose rules the host enforces beyond the scope.
            [GrantTools.ListAgentRequests] = McpScopes.AgentsGrant,
            [GrantTools.GrantAgent] = McpScopes.AgentsGrant,
            [GrantTools.EditAgentScopes] = McpScopes.AgentsGrant,
            [GrantTools.RevokeAgent] = McpScopes.AgentsGrant,
        },
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [WindowTools.OpenWindow] = McpToolSet.NoDataNotice,

            // The agent grants (local ADR 0058 §5): a request, a grant, a trim or a revoke.
            [AccessTools.RequestAccess] = AgentChanges,
            [GrantTools.GrantAgent] = AgentChanges,
            [GrantTools.EditAgentScopes] = AgentChanges,
            [GrantTools.RevokeAgent] = AgentChanges,
        })
    {
        // request_access alone, served under no scope: an agent that lacks a scope is the one
        // that must ask for it (local ADR 0058 §5).
        RequesterTools = [AccessTools.RequestAccess],
    };
}
