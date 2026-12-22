namespace Backlog.SharedKernel.Mcp;

/// <summary>
/// The agent roles a grant can be made with (local ADR 0093 §10), each with the scopes it fills
/// in: what the Agents card's Add agent form offers and what the app's own start-up grants are
/// made from, so the two cannot drift apart.
/// </summary>
public static class McpAgentRoles
{
    /// <summary>The role that matches no preset, and the one a changed switch turns any role into.</summary>
    public const string Custom = "Custom";

    /// <summary>Every role, Custom last. Every preset holds only <see cref="McpScopes.Grantable"/>
    /// scopes that are not locked.</summary>
    public static IReadOnlyList<McpAgentRole> All { get; } =
    [
        new("Coding agent", [McpScopes.WorkRead, McpScopes.WorkWrite, McpScopes.DevbookRead, McpScopes.DevbookWrite, McpScopes.NotifyAsk, McpScopes.UiOpen]),
        new("Delivery flow", [McpScopes.WorkRead, McpScopes.WorkWrite, McpScopes.RunsWrite, McpScopes.DevbookRead, McpScopes.NotifyAsk]),
        new("Read-only + capture", [McpScopes.WorkRead, McpScopes.DevbookRead, McpScopes.InboxCapture]),
        new("Manager", [McpScopes.SessionsDispatch, McpScopes.WorkRead, McpScopes.WorkWrite]),
        new(Custom, []),
    ];

    /// <summary>The preset scopes of <paramref name="role"/>, or null for Custom or a name no
    /// role has: those keep the switches as they are.</summary>
    public static IReadOnlyList<string>? PresetOf(string? role) =>
        All.FirstOrDefault(candidate => candidate.Name == role && candidate.Name != Custom)?.Scopes;
}

/// <summary>A role a grant can be made with, and the scopes it fills the switches with.</summary>
public sealed record McpAgentRole(string Name, IReadOnlyList<string> Scopes);
