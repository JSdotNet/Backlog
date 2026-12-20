using System.Text.Json;

using Backlog.Infrastructure.Mcp;

namespace Backlog.Desktop.UI.Mcp;

/// <summary>
/// Which scope each served tool requires (local ADR 0093 §11), read off the channel's
/// composed catalog (<see cref="BacklogMcpTools.Catalog"/>). Each module states its own tools'
/// scopes in the set its adapters ship; this is where the scope policies and the step-up ask.
/// </summary>
public static class McpToolScopes
{
    /// <summary>Every served tool and the scope it requires.</summary>
    public static IReadOnlyDictionary<string, string> All => BacklogMcpTools.Catalog.Scopes;

    /// <summary>The tools served under no scope that a requester may call:
    /// <c>request_access</c> alone (local ADR 0093 §12).</summary>
    public static IReadOnlySet<string> RequesterTools => BacklogMcpTools.Catalog.RequesterTools;

    /// <summary>The arguments that need a scope beyond their tool's, and the scope.</summary>
    public static IReadOnlyList<McpArgumentScope> ArgumentScopes => BacklogMcpTools.Catalog.ArgumentScopes;

    /// <summary>The scope <paramref name="toolName"/> requires, or null for a tool no set
    /// names — which the call filter refuses rather than lets through.</summary>
    public static string? ScopeOf(string? toolName) => BacklogMcpTools.Catalog.ScopeOf(toolName);

    /// <summary>The argument of a call that needs a scope beyond <see cref="ScopeOf"/>, and
    /// that scope (<see cref="McpToolCatalog.ArgumentScopeOf"/>).</summary>
    public static (string Argument, string Scope)? ArgumentScopeOf(string? toolName, IDictionary<string, JsonElement>? arguments) =>
        BacklogMcpTools.Catalog.ArgumentScopeOf(toolName, arguments);
}
